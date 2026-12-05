using System;
using System.Collections.Generic;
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

        /// <summary>함께 겪은 일로 치는 사실 이름 하나 (relations.bondFacts의 첫째).</summary>
        static string BondKind => _data.Balance.Relations.BondFacts[0];

        /// <summary>두 사람이 함께 겪은 일의 사실을 남긴다(임시 중요도 2). 구독한 관계 규칙이 인연을 기록한다.</summary>
        static LogEntry Bond(World w, Relation r, int importance = 2, string textKey = null) =>
            w.Log.Record(w.Clock.Tick, LogType.Interaction, BondKind, importance, new[] { r.From, r.To }, textKey: textKey);

        /// <summary>호감·신뢰를 단짝 문턱 위로 올린다.</summary>
        static void OverBestFriendThreshold(World w, Relation r)
        {
            var f = Fact(w);
            r.AddAffinity(f.Id, 75f, w.Clock.Tick);
            r.AddTrust(f.Id, 65f, w.Clock.Tick); // 10 + 65
        }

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
            sys.Register(w);
            Bond(w, ab); // 단짝은 인연이 있어야 한다 (5.1 인연, 2026-12-06)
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

        // ---------- 인연: 단짝은 함께 겪은 일이 있어야 한다 (5.1 인연, 11 Q93 ②) ----------

        [Test]
        public void Bond_ThresholdWithoutBond_StaysFriend()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            OverBestFriendThreshold(w, ab);
            sys.RefreshLabel(w, ab);
            Assert.IsFalse(ab.HasBond);
            Assert.AreEqual("friend", ab.Label, "문턱만 넘고 함께 겪은 일이 없으면 친구에 머문다");
        }

        [Test]
        public void Bond_BondAndThreshold_BecomesBestFriend()
        {
            var (w, sys, ab, ba) = Pair();
            sys.Register(w);
            OverBestFriendThreshold(w, ab);
            var shared = Bond(w, ab);
            Assert.IsTrue(ab.HasBond && ba.HasBond, "인연은 두 방향에 같은 값");
            Assert.AreEqual(shared.Id, ab.BondFactId);
            Assert.AreEqual(shared.Id, ba.BondFactId);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label);
        }

        [Test]
        public void Bond_BondBeforeThreshold_BecomesBestFriendWhenThresholdCrossed()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            Bond(w, ab);
            sys.RefreshLabel(w, ab);
            Assert.IsNull(ab.Label, "인연만으로는 라벨이 생기지 않는다");
            OverBestFriendThreshold(w, ab);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label, "인연이 먼저, 문턱이 나중이어도 단짝");
        }

        [Test]
        public void Bond_ThresholdBeforeBond_FriendBecomesBestFriendAtNextRefresh()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            OverBestFriendThreshold(w, ab);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("friend", ab.Label);
            Bond(w, ab);
            Assert.AreEqual("friend", ab.Label, "인연이 생긴 순간에는 라벨을 바로 바꾸지 않는다");
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label, "다음 라벨 갱신에서 단짝");
        }

        [Test]
        public void Bond_ManyDaysLater_StaysAndFactIsKept()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            var shared = Bond(w, ab, importance: 2);
            Assert.AreEqual(Tier.Permanent, w.Log.Get(shared.Id).Tier, "인연이 된 임시 사실은 그 자리에서 영구로 승격");
            int days = _data.Balance.Log.VolatileDays + 30; // 임시 보관과 기억 수명(10~27일)을 넘긴다
            for (int d = 0; d < days; d++)
            {
                for (int i = 0; i < SimClock.MinutesPerDay; i++) w.Clock.Advance();
                w.Log.Prune(w.Clock.Tick);
                sys.DailyUpdate(w);
            }
            Assert.IsTrue(ab.HasBond, "인연은 옅어지지 않는다");
            Assert.AreEqual(shared.Id, ab.BondFactId);
            Assert.IsNotNull(w.Log.Get(shared.Id), "인연 사실은 로그에서 지워지지 않는다");
            OverBestFriendThreshold(w, ab);
            sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label, "오래전에 함께 겪은 일도 인연이다");
        }

        [Test]
        public void Bond_FactWithThreeActors_BondsEveryPair()
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            var p = new[] { Person(w), Person(w), Person(w) };
            var sys = new RelationSystem(_data);
            sys.CreateFirstImpressions(w);
            sys.Register(w);
            var shared = w.Log.Record(w.Clock.Tick, LogType.Battle, BondKind, 2, new[] { p[2].Id, p[0].Id, p[1].Id });
            foreach (var a in p)
                foreach (var b in p)
                    if (a != b) Assert.AreEqual(shared.Id, w.Relations.Get(a.Id, b.Id).BondFactId, $"{a.Id}→{b.Id}");
        }

        [Test]
        public void Bond_FactNotInList_IsNoBond()
        {
            var (w, sys, ab, ba) = Pair();
            sys.Register(w);
            Assert.IsFalse(_data.Balance.Relations.BondFacts.Contains("Chat"));
            w.Log.Record(w.Clock.Tick, LogType.Interaction, "Chat", 3, new[] { ab.From, ab.To });
            Assert.IsFalse(ab.HasBond || ba.HasBond, "목록에 없는 사실은 인연이 아니다");
        }

        [Test]
        public void Bond_FailedInteraction_IsNoBond()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            Bond(w, ab, textKey: "log.interaction." + BondKind + ".fail");
            Assert.IsFalse(ab.HasBond, "거절된 위로·사과는 함께 겪은 일이 아니다");
        }

        [Test]
        public void Bond_SecondSharedFact_KeepsFirst()
        {
            var (w, sys, ab, ba) = Pair();
            sys.Register(w);
            var first = Bond(w, ab);
            Bond(w, ba);
            Assert.AreEqual(first.Id, ab.BondFactId, "첫 일이 남는다");
            Assert.AreEqual(first.Id, ba.BondFactId);
        }

        [Test]
        public void Bond_BecomingBestFriend_LabelFactCitesBondFact()
        {
            var (w, sys, ab, _) = Pair();
            sys.Register(w);
            var shared = Bond(w, ab);
            for (int i = 0; i < 3 * _data.Balance.Log.VolatileMax; i++) Fact(w); // 임시 링 버퍼를 넘치게 해도
            OverBestFriendThreshold(w, ab);
            var became = sys.RefreshLabel(w, ab);
            Assert.AreEqual("best_friend", ab.Label);
            var cite = became.Causes.FirstOrDefault(c => c.Entry == shared.Id);
            Assert.AreEqual(shared.Id, cite.Entry, "[왜?]가 함께 겪은 일을 가리킨다");
            Assert.AreEqual(CauseKind.Trigger, cite.Kind);
        }

        [Test]
        public void Bond_StartingLabelOverThreshold_KeepsLabelWithBackstoryBond()
        {
            var w = new World(1UL, 0, RunPhase.Life, _data.Balance.Log);
            var a = Person(w);
            var b = Person(w);
            var sys = new RelationSystem(_data);
            sys.CreateFirstImpressions(w);
            var story = w.Log.Record(w.Clock.Tick, LogType.StateChange, RelationSystem.BackstoryKind, 3, new[] { a.Id, b.Id });
            var ab = w.Relations.Get(a.Id, b.Id);
            var ba = w.Relations.Get(b.Id, a.Id);
            ab.Affinity.SetInitial(80f);
            ab.Trust.SetInitial(80f);
            sys.InitializeLabels(w);
            Assert.AreEqual("best_friend", ab.Label, "시작 라벨은 깎지 않는다 (5.2)");
            Assert.AreEqual(story.Id, ab.BondFactId, "사연 사실이 인연");
            Assert.AreEqual(story.Id, ba.BondFactId);
            Assert.IsFalse(w.Log.Permanent.Any(e => e.SubType == "LabelChanged"), "시작 라벨은 사실이 아니다");
        }

        [Test]
        public void Bond_SameSeedSameHashAndSaveLoadKeepsIt()
        {
            static World Run()
            {
                var w = NewRun.Create(_data, 18UL, "first_winter", RunPhase.Life, "demo", new RunOptions { Tutorial = true });
                var bot = new BasicBot(_data);
                for (long guard = 0; guard < 2_000_000 && !w.Relations.All.Any(r => r.HasBond) && w.Clock.Day < 12; guard++)
                {
                    if (w.Run.Phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                    if (w.Run.Phase == RunPhase.BattleResult) w.Enqueue(new AcknowledgeCommand());
                    foreach (var d in w.Decisions.Items.Where(d => d.Urgent).ToList())
                        w.Enqueue(new Talehold.Sim.Events.ChooseDecisionCommand(d.Id, d.Storylet.Decision.DefaultChoice));
                    bot.BeforeTick(w);
                    w.Tick();
                }
                return w;
            }

            var a = Run();
            var b = Run();
            Assert.IsTrue(a.Relations.All.Any(r => r.HasBond), "런 안에서 인연이 생겼다");
            StringAssert.Contains(" bond ", StateHasher.Dump(a), "인연은 상태 해시에 든다");
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(b), "같은 시드 → 같은 인연·해시");

            var json = SaveSerializer.ToJson(Talehold.Sim.Save.SaveBuilder.Build(a, _data, 1.0));
            var loaded = Talehold.Sim.Save.SaveBuilder.Load(_data, SaveSerializer.FromJson(json));
            Assert.AreEqual(StateHasher.HashText(a), StateHasher.HashText(loaded), "저장 → 불러오기 뒤 같은 인연·해시");
        }

        [Test]
        public void Validator_BondFactsUnknownKind_IsError()
        {
            var errors = ValidateBonds(new[] { "NoSuchFactKind" });
            Assert.IsTrue(errors.Any(e => e.ToString().Contains("bondFacts") && e.ToString().Contains("NoSuchFactKind")), string.Join("\n", errors));
        }

        [Test]
        public void Validator_RequiresBondWithEmptyBondFacts_IsError()
        {
            var errors = ValidateBonds(new string[0]);
            Assert.IsTrue(errors.Any(e => e.ToString().Contains("requiresBond")), string.Join("\n", errors));
        }

        static List<DataError> ValidateBonds(string[] bondFacts)
        {
            var data = new GameData { Balance = new BalanceDef() };
            data.Balance.Relations.Labels.Add(new RelationLabelDef { Id = "close", Affinity = new float?[] { 70f, null }, RequiresBond = true, Importance = 4 });
            data.Balance.Relations.BondFacts.AddRange(bondFacts);
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors;
        }
    }
}
