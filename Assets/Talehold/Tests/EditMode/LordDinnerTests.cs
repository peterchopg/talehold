using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Social;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 성주의 식탁이 모이고, 차려지고, 손님들이 이야기한다 (24장 단계 1b, 24.18).
    /// 세계는 인라인 정의로 만든다(LordOccasionTests와 같은 방식): 식당 한 곳(식탁 하나, 자리 넷), 주민 넷.
    /// </summary>
    public class LordDinnerTests
    {
        // ---------- 인라인 정의 ----------

        /// <summary>잡담·밥상 이야기(식탁 전용)·언쟁(호감 −10 이하, 실패하면 주먹다짐)·주먹다짐·가르침·마찰·밥상머리 이야기.</summary>
        const string InteractionsJson = @"[
            { ""id"": ""chat"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""잡담"", ""importance"": 1, ""durationMinutes"": 10, ""cooldownHours"": 1,
              ""tendency"": { ""base"": 10 }, ""successChance"": 0.85,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 2 }, { ""who"": ""both"", ""axis"": ""trust"", ""delta"": 1 } ],
              ""failure"": [ { ""who"": ""selfToTarget"", ""axis"": ""affinity"", ""delta"": -2 } ] },
            { ""id"": ""argue"", ""motion"": ""shout"", ""targetMotion"": ""shout"", ""name"": ""언쟁"", ""importance"": 2, ""durationMinutes"": 20, ""cooldownHours"": 6,
              ""condition"": ""relation(self, target).affinity <= -10"", ""tendency"": { ""base"": 3 }, ""successChance"": 0.3, ""fixedChance"": true,
              ""restoresSocialOnSuccess"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""respect"", ""delta"": 4 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -6 } ],
              ""escalate"": { ""to"": ""brawl"", ""chance"": 0.2 } },
            { ""id"": ""brawl"", ""motion"": ""punch"", ""targetMotion"": ""punch"", ""name"": ""주먹다짐"", ""importance"": 3, ""durationMinutes"": 10, ""cooldownHours"": 6, ""selectable"": false,
              ""restoresSocialOnSuccess"": false, ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -12 } ] },
            { ""id"": ""passive_teach"", ""name"": ""가르침"", ""importance"": 2, ""durationMinutes"": 1, ""cooldownHours"": 0, ""selectable"": false,
              ""success"": [ { ""who"": ""targetToSelf"", ""axis"": ""respect"", ""delta"": 2.5 } ] },
            { ""id"": ""friction"", ""name"": ""마찰"", ""importance"": 1, ""durationMinutes"": 1, ""cooldownHours"": 0, ""selectable"": false,
              ""restoresSocialOnSuccess"": false, ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] },
            { ""id"": ""meal_talk"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""밥상머리 이야기"", ""importance"": 1, ""durationMinutes"": 1, ""cooldownHours"": 3, ""selectable"": false,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 3 } ] },
            { ""occasionOnly"": true,
              ""id"": ""table_talk"", ""motion"": ""talk"", ""targetMotion"": ""talk"", ""name"": ""밥상 이야기"", ""importance"": 2, ""durationMinutes"": 10, ""cooldownHours"": 12,
              ""tendency"": { ""base"": 12 }, ""successChance"": 0.8,
              ""success"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": 6 }, { ""who"": ""both"", ""axis"": ""trust"", ""delta"": 3 } ],
              ""failure"": [ { ""who"": ""both"", ""axis"": ""affinity"", ""delta"": -2 } ] }
        ]";

        static readonly string[] InteractionIdsInData = { "chat", "argue", "brawl", "passive_teach", "friction", "meal_talk", "table_talk" };

        static GameData Data(string interactions = InteractionsJson)
        {
            var data = new GameData
            {
                Balance = JsonData.Parse<BalanceDef>("{}"),
                Interactions = JsonData.Parse<List<InteractionDef>>(interactions),
            };
            var strings = new Dictionary<string, string>();
            foreach (var id in InteractionIdsInData)
            {
                strings["log.interaction." + id] = "{0:이/가} {1:와/과} " + id;
                strings["log.interaction." + id + ".fail"] = "{0:이/가} {1:와/과} " + id + " 실패";
            }
            data.Languages["ko"] = new Talehold.Data.Text.Strings(strings);
            Validator.Validate(data, new List<DataError>()); // 조건식 파싱 (05 5.3). 시험 정의의 빈칸 오류는 보지 않는다
            return data;
        }

        static World Pair(GameData data, ulong seed = 1UL, int n = 2)
        {
            var w = new World(seed, 18 * SimClock.MinutesPerHour, Talehold.Sim.Run.RunPhase.Life, data.Balance.Log);
            for (int i = 0; i < n; i++)
            {
                var c = new Character(w.Ids.NextCharacter(), "t", "T" + i, "human", "adult", data.Balance.Log);
                for (int s = 0; s < StatBlock.Count; s++) c.Stats[(StatId)s] = 10;
                c.Position = new Tile(2 + i, 2);
                c.Activity = Activity.Eating;
                w.Characters.Add(c);
            }
            foreach (var a in w.Characters.All)
                foreach (var b in w.Characters.All)
                    if (a.Id != b.Id)
                    {
                        var r = w.Relations.Add(new Relation(a.Id, b.Id, 1f, data.Balance.Log, 0));
                        r.Affinity.SetInitial(0f);
                        r.Trust.SetInitial(10f);
                        r.Respect.SetInitial(10f);
                    }
            return w;
        }

        static Character C(World w, int id) => w.Characters.Get(new CharacterId(id));

        static IEnumerable<LogEntry> Facts(World w) => w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value);

        // ---------- 진입점 (24.5 확인한 사실) ----------

        [Test]
        public void Interact_L7Path_SkipsOccasionOnlyKinds()
        {
            var data = Data();
            var w = Pair(data);
            var sys = new InteractionSystem(data);
            var table = data.Interaction("table_talk");
            Assert.AreEqual(0f, sys.TendencyWeight(w, C(w, 1), C(w, 2), table), "L7 추첨에서는 후보가 아니다");
            Assert.Greater(sys.TendencyWeight(w, C(w, 1), C(w, 2), table, null, true), 0f, "차려진 자리의 판정에서는 후보다");

            // occasionOnly 종류가 있어도 L7 경로는 같은 순서로 같은 난수를 뽑는다: 그 종류가 없는 정의와 결과·난수 상태가 같다.
            var without = Data(InteractionsJson.Replace("\"table_talk\"", "\"table_talk_unused\"").Replace("\"occasionOnly\": true,", "\"selectable\": false,"));
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var a = Pair(data, seed);
                var b = Pair(without, seed);
                long? ua = new InteractionSystem(data).Interact(a, C(a, 1), C(a, 2));
                long? ub = new InteractionSystem(without).Interact(b, C(b, 1), C(b, 2));
                Assert.AreEqual(ub, ua);
                var fa = Facts(a).Single(e => e.Type == LogType.Interaction);
                var fb = Facts(b).Single(e => e.Type == LogType.Interaction);
                Assert.AreEqual(fb.SubType, fa.SubType, $"시드 {seed}: 같은 종류");
                Assert.AreEqual(fb.TextKey, fa.TextKey, $"시드 {seed}: 같은 성공·실패");
                Assert.AreNotEqual("table_talk", fa.SubType);
                Assert.AreEqual(b.Rng[RngStream.Social].NextDouble(), a.Rng[RngStream.Social].NextDouble(), $"시드 {seed}: 같은 수의 난수를 뽑았다");
            }
        }

        [Test]
        public void InteractAtOccasion_DoesNotBind()
        {
            var data = Data();
            var w = Pair(data);
            var a = C(w, 1);
            var b = C(w, 2);
            var trigger = w.Log.Record(w.Clock.Tick, LogType.Outcome, "OccasionHeld", 3, new[] { a.Id, b.Id });
            var talk = new InteractionSystem(data).InteractAtOccasion(w, a, b, trigger.Id);

            Assert.IsNotNull(talk);
            Assert.AreEqual(-1, a.BusyUntilTick, "묶지 않는다");
            Assert.AreEqual(-1, b.BusyUntilTick);
            Assert.AreEqual(Activity.Eating, a.Activity, "활동을 바꾸지 않는다");
            Assert.AreEqual(Activity.Eating, b.Activity);
            Assert.AreEqual(1, w.Interactions.Today(a.Id, b.Id), "오늘 횟수는 센다");
            Assert.AreEqual(w.Clock.Tick, w.Interactions.LastTick(a.Id, b.Id, talk.Kind.Id), "쿨다운 기록도 남는다");
            Assert.AreEqual(talk.Kind.Id, talk.Fact.SubType);
            CollectionAssert.AreEqual(new[] { a.Id, b.Id }, talk.Fact.Actors, "건 쪽 먼저");
        }

        [Test]
        public void InteractAtOccasion_CausesIncludeTrigger()
        {
            var data = Data();
            var w = Pair(data);
            var trigger = w.Log.Record(w.Clock.Tick, LogType.Outcome, "OccasionHeld", 3, new[] { new CharacterId(1), new CharacterId(2) });
            var talk = new InteractionSystem(data).InteractAtOccasion(w, C(w, 1), C(w, 2), trigger.Id);
            var link = talk.Fact.Causes.Single(c => c.Entry == trigger.Id);
            Assert.AreEqual(CauseKind.Trigger, link.Kind, "만남의 계기 (12.7 경로 D2)");
        }

        // ---------- 검증기 (24.11) ----------

        static List<string> InteractionErrors(GameData data)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Where(e => e.Source == "interactions.json").Select(e => e.Message).ToList();
        }

        [Test]
        public void Validator_OccasionOnlyNotSelectable_Error()
        {
            Assert.IsFalse(InteractionErrors(Data()).Any(m => m.Contains("occasionOnly")), "occasionOnly만 켠 정의는 맞다");
            var both = Data(InteractionsJson.Replace("\"occasionOnly\": true,", "\"occasionOnly\": true, \"selectable\": false,"));
            var errors = InteractionErrors(both);
            Assert.IsTrue(errors.Any(m => m.Contains("table_talk: occasionOnly와 selectable:false를 함께 켤 수 없습니다")), string.Join("\n", errors));
        }
    }
}
