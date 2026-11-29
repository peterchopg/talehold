using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class RelationTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static Character Person(World w, string race = "human", params string[] traits)
        {
            var c = new Character(w.Ids.NextCharacter(), "t", "T", race, "adult", _data.Balance.Log);
            for (int i = 0; i < StatBlock.Count; i++) c.Stats[(StatId)i] = 10;
            c.Traits.AddRange(traits);
            w.Characters.Add(c);
            return c;
        }

        /// <summary>두 사람과 관계, 관계 규칙. 첫인상은 0·10·10에서 시작하도록 맞춘다.</summary>
        static (World w, RelationSystem sys, Relation ab, Relation ba) Pair(string raceA = "human", string raceB = "human")
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            var a = Person(w, raceA);
            var b = Person(w, raceB);
            var sys = new RelationSystem(_data);
            sys.CreateFirstImpressions(w);
            var ab = w.Relations.Get(a.Id, b.Id);
            var ba = w.Relations.Get(b.Id, a.Id);
            foreach (var r in new[] { ab, ba })
            {
                r.Affinity.SetInitial(0f);
                r.Trust.SetInitial(10f);
                r.Respect.SetInitial(10f);
            }
            sys.InitializeLabels(w);
            return (w, sys, ab, ba);
        }

        static LogEntry Fact(World w, int importance = 2) => w.Log.Record(w.Clock.Tick, LogType.Interaction, "Chat", importance, null);

        // ---------- 단계 1: 축·장부·라벨 ----------

        [Test]
        public void Relation_AxesChangeOnlyWithFactIds()
        {
            var (w, _, ab, _) = Pair();
            Assert.Throws<ArgumentException>(() => ab.AddAffinity(default, 5f, 0));
            var chat = Fact(w);
            ab.AddAffinity(chat.Id, 5f, 0);
            Assert.AreEqual(5f, ab.Affinity.Value);
            Assert.AreEqual(chat.Id, ab.Affinity.Ledger.Items.Single().Entry);
        }

        [Test]
        public void Label_DoesNotFlickerNearBoundary()
        {
            var (w, sys, ab, _) = Pair();
            var chats = Enumerable.Range(0, 3).Select(_ => Fact(w)).ToList();
            ab.AddAffinity(chats[0].Id, 41f, 0);
            ab.AddTrust(chats[1].Id, 31f, 0);
            var became = sys.RefreshLabel(w, ab);
            Assert.AreEqual("friend", ab.Label);
            Assert.AreEqual(3, became.Importance);
            CollectionAssert.IsSubsetOf(new[] { chats[0].Id, chats[1].Id }, became.Causes.Select(c => c.Entry), "원인 = 축 장부의 상위 기여자");
            Assert.AreEqual(Tier.Permanent, w.Log.Get(chats[0].Id).Tier, "인용된 임시 상호작용은 승격");

            var argue = Fact(w);
            ab.AddAffinity(argue.Id, -4f, 0); // 37: 들어가는 값(40) 아래지만 나오는 값(35) 위
            Assert.IsNull(sys.RefreshLabel(w, ab), "경계 근처에서는 라벨이 그대로");
            Assert.AreEqual("friend", ab.Label);

            ab.AddAffinity(argue.Id, -3f, 0); // 34
            var lost = sys.RefreshLabel(w, ab);
            Assert.IsNull(ab.Label, "35 아래로 내려가야 멀어진다");
            Assert.AreEqual(argue.Id, lost.Causes.First().Entry, "멀어진 원인 = 호감을 깎은 기여자");
        }

        [Test]
        public void Label_UpgradesAndStaysWithMargin()
        {
            var (w, sys, ab, _) = Pair();
            var f = Fact(w);
            ab.AddAffinity(f.Id, 72f, 0);
            ab.AddTrust(f.Id, 62f, 0);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label);
            ab.AddAffinity(f.Id, -6f, 0); // 66
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label, "절친은 65 아래로 내려가야 나온다");
        }

        [Test]
        public void Label_OrderAndRangeLabels()
        {
            var (w, sys, ab, _) = Pair();
            var f = Fact(w);
            sys.RefreshLabel(w, ab);
            Assert.IsNull(ab.Label, "호감 0 근처는 그냥 아는 사이 (라벨 없음)");
            ab.AddAffinity(f.Id, -10f, 0);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("awkward", ab.Label, "호감 −20~−5");
            ab.AddRespect(f.Id, 45f, 0); // 55
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("rival", ab.Label, "위에서부터: 라이벌이 서먹함보다 먼저");
            ab.AddAffinity(f.Id, -40f, 0); // −50
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("hostile", ab.Label);
            ab.AddAffinity(f.Id, -30f, 0); // −80: 원수는 핵심 기억이 있어야
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("hostile", ab.Label);
        }

        [Test]
        public void Trust_ElvesGainSlowly()
        {
            // 03 3.5에서 엘프 기본 배수가 빠졌다(2026-11-27). 배수를 쓰는 길은 데이터로 남아 있어 잠시 준다.
            var elf = _data.Races.Find(r => r.Id == "elf");
            float before = elf.TrustGainMultiplier;
            elf.TrustGainMultiplier = 0.7f;
            try
            {
                var (w, _, ab, ba) = Pair("elf", "human");
                var f = Fact(w);
                ab.AddTrust(f.Id, 10f, 0);
                ba.AddTrust(f.Id, 10f, 0);
                Assert.AreEqual(17f, ab.Trust.Value, 1e-4, "신뢰 증가 배수 ×0.7");
                Assert.AreEqual(20f, ba.Trust.Value, 1e-4);
                ab.AddTrust(f.Id, -10f, 0);
                Assert.AreEqual(7f, ab.Trust.Value, 1e-4, "줄어드는 변화에는 곱하지 않는다");
            }
            finally { elf.TrustGainMultiplier = before; }
        }

        [Test]
        public void Decay_AfterQuietDaysTowardZeroWithoutLedger()
        {
            var (w, sys, ab, _) = Pair();
            var f = Fact(w);
            ab.AddAffinity(f.Id, 10f, 0);
            for (int d = 0; d < 3; d++)
            {
                for (int i = 0; i < SimClock.MinutesPerDay; i++) w.Clock.Advance();
                sys.DailyUpdate(w);
            }
            Assert.AreEqual(10f - 0.2f, ab.Affinity.Value, 1e-4, "마지막 상호작용 3일 뒤부터 하루 0.2");
            Assert.AreEqual(10f, ab.Affinity.Ledger.Items.Single().Delta, 1e-4, "감쇠는 장부에 적지 않는다");

            ab.AddAffinity(f.Id, 40f, 0); // 49.8
            sys.DailyUpdate(w);
            Assert.AreEqual(49.8f, ab.Affinity.Value, 1e-3, "|호감| 40 이상은 감쇠하지 않는다");
        }

        // ---------- 단계 2: 첫인상·시작 관계 ----------

        [Test]
        public void FirstImpression_RaceAttitudeAndCompat()
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            var observer = Person(w, "orc");
            var openOrc = Person(w, "orc", "open_minded");
            var bigotOrc = Person(w, "orc", "bigoted");
            var elf = Person(w, "elf");
            var kind = Person(w, "human", "kind");
            var coward = Person(w, "human", "coward");
            var sys = new RelationSystem(_data);

            Assert.AreEqual(-1f, sys.RaceAttitude(observer, elf));
            Assert.AreEqual(-0.5f, sys.RaceAttitude(openOrc, elf), "개방적 ×0.5");
            Assert.AreEqual(-1.5f, sys.RaceAttitude(bigotOrc, elf), "편협 ×1.5");
            Assert.AreEqual(0f, sys.RaceAttitude(observer, openOrc), "같은 종족은 0");
            Assert.AreEqual(sys.TraitCompat(kind, coward), sys.TraitCompat(coward, kind), "궁합은 대칭 (검증기가 데이터를 확인)");
            Assert.AreEqual(5f, sys.TraitCompat(kind, coward));

            sys.CreateFirstImpressions(w);
            var r = w.Relations.Get(observer.Id, elf.Id);
            Assert.That(r.Affinity.Value, Is.InRange(-1f - 10f, -1f + 10f), "종족 태도 + 매력(10 → 0) ± 노이즈 10");
            Assert.AreEqual(10f, r.Trust.Value);
            Assert.IsEmpty(r.Affinity.Ledger.Items, "첫인상은 초기값이라 장부에 적지 않는다");
            Assert.AreEqual(6 * 5, w.Relations.Count, "모든 방향 쌍");
        }

        [Test]
        public void NewRun_SameSeedSameRelationsWithBackstories()
        {
            var a = NewRun.Create(_data, 9UL, "first_winter", RunPhase.Life);
            var b = NewRun.Create(_data, 9UL, "first_winter", RunPhase.Life);
            CollectionAssert.AreEqual(a.Relations.All.Select(r => r.ToString()), b.Relations.All.Select(r => r.ToString()), "같은 시드 → 같은 초기 관계");

            var stories = a.Log.Permanent.Where(e => e.SubType == "Backstory").ToList();
            Assert.AreEqual(_data.Balance.Relations.StartingTemplatePairs, stories.Count);
            Assert.AreEqual(4, stories.SelectMany(s => s.Actors).Distinct().Count(), "겹치지 않는 두 쌍");
            var s0 = stories[0];
            var rel = a.Relations.Get(s0.Actors[0], s0.Actors[1]);
            var touched = new[] { rel.Affinity, rel.Trust, rel.Respect }.SelectMany(t => t.Ledger.Items).Select(x => x.Entry).Distinct().ToList();
            CollectionAssert.Contains(touched, s0.Id, "\"왜 둘이 이런 사이인가\"의 답 = 사연 사실");
            Assert.IsFalse(a.Log.Permanent.Any(e => e.SubType == "LabelChanged"), "시작 라벨은 사실이 아니다");
        }
    }
}
