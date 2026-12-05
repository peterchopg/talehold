using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>
    /// 스토리렛 납득 검사기 1판 (17.4, 17.9 단계 5의 일부). 규칙마다 인라인 스토리렛으로 "걸린다 / 안 걸린다"를 보고,
    /// 실제 데이터 전체는 기준 목록(알려진 위반)과 맞춘다. 실제 데이터를 읽는 시험은 마지막 하나뿐이다.
    /// </summary>
    public class StoryletPlausibilityTests
    {
        // ---------- 실제 데이터 기준 목록 ----------
        // 열쇠: "규칙 스토리렛[ 배역]". 줄마다 왜 지금은 두는지 / 무엇을 고치면 풀리는지.
        // 스토리렛 데이터는 이 작업에서 고치지 않는다(PM이 콘텐츠 PR로 고친다). 고치면 그 줄을 지운다.

        static readonly string[] LifeBaseline =
        {
            // N2 진짜: 편견 있는 이가 다른 종족을 헐뜯는데 대상 근거가 호감 -10 이하뿐이다. 풀림: 호감 -20 이하로 조이거나 대상에 대한 부정 기억·동기를 조건에 더한다.
            "N2 whispers target",
            // N2 오탐(어림): 시샘하는 쪽(rival)이 행위자인데 첫 배역이 master라 master가 rival을 해친 것으로 읽힌다. 풀림: design.target(17.4) 또는 배역 순서를 rival 먼저로.
            "N2 craft_envy rival",
            // N2 오탐(어림): craft_envy와 같은 꼴. 시샘하는 쪽(rival)이 스스로 기분이 깎이는데 첫 배역이 상 받은 이라 그가 rival을 해친 것으로 읽힌다.
            // 근거는 rival→상 받은 이 앙금·맞수(24.6 부름 사건). 풀림: design.target(17.4) 또는 배역 순서를 rival 먼저로.
            "N2 audience_reward_envy rival",
            // N2 오탐(어림): 듣는 이의 생각이 바뀌는 뒷말. 근거는 speaker→subject 앙금(motive grudge)인데 효과의 상대는 subject다. 풀림: design.target·basis(17.4).
            "N2 gossip listener",
            // N2 오탐(어림): 듣는 이가 뒷말에 반발해 speaker를 덜 믿는 반응이다. 풀림: design.target(17.4).
            "N2 gossip_defended listener",
            // N2 오탐(어림): 모욕당한 이가 곱씹는 반응. 근거는 victim의 Insulted 기억(대상 쪽 기억)이다. 풀림: design.target(17.4).
            "N2 insult_brooding victim",
            // N8: onFact인데 쿨다운도 once도 없다. 죽음 하나에 한 번이라 지금은 반복이 드물다. 풀림: cooldownDays(perRole) 또는 once.
            "N8 funeral",
            // N8: 위와 같다(죽음 → 애도). 풀림: cooldownDays perRole:mourner.
            "N8 mourning",
            // N8: 구조 사실 하나에 한 번. 풀림: cooldownDays perRole:saved.
            "N8 thanks_gift",
            // N8: 웨이브 방어마다 한 번. 풀림: cooldownDays 1 이상.
            "N8 victory_toast",
            // P1: 결정 사건. 계기(brawl)가 근거지만 성격 어휘가 없다. 풀림: 배역 priority에 has·relation 등(예: 성미 급한 특성) 더하기.
            "P1 brawl_punishment",
            // P1: 잔치 제안이 기분·식량·최근 사실만 본다. 풀림: 제안자 filter·priority에 특성(사교적 등)이나 관계.
            "P1 feast_proposal",
            // P1: 적성 발견이 직무·기술만 본다. 풀림: priority에 특성(성실 등)이나 배운 기억.
            "P1 found_calling",
            // P1: 영웅 탄생 결정이 명성·순간만 본다. 풀림: priority에 특성(명예 등). 영웅 줄기(03 3.13)와 함께 본다.
            "P1 hero_birth",
            // P1: 식량 걱정이 충성·식량만 본다. 풀림: filter에 특성(겁 많음·근심) 또는 가족·친구 관계.
            "P1 pantry_worry",
            // P1: 휴식 요청이 스트레스·피로·불만만 본다. 풀림: 특성(게으름·당당함)으로 갈래를 나눈다.
            "P1 rest_request",
            // P1: 몰래 먹기가 배고픔·체불만 본다. 풀림: 특성(정직하지 않음 등)으로 갈래를 나눈다.
            "P1 sneak_food",
            // P1: 부름에서 말을 아끼는 반응이 충성(< 30)만 본다(24.6 부름 사건 첫 묶음). 풀림: 특성(과묵·의심 많음 등)으로 갈래를 나눈다.
            "P1 audience_listen_guarded",
        };

        /// <summary>tutorial.json(캠페인 담당)의 위반. 지금은 없다. 생기면 고치지 말고 캠페인 담당에게 넘긴다.</summary>
        static readonly string[] TutorialBaseline = { };

        [Test]
        public void StoryletPlausibility_RealData_MatchesBaseline()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Data");
            var result = DataLoader.LoadAll(dir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            var fileOf = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in Directory.GetFiles(Path.Combine(dir, "storylets"), "*.json").OrderBy(p => p, StringComparer.Ordinal))
                foreach (var s in JsonData.LoadFile<List<StoryletDef>>(path))
                    fileOf[s.Id] = Path.GetFileName(path);

            var found = StoryletLint.Run(result.Data, fileOf);
            Check(found.Where(v => v.File != TutorialFile).ToList(), LifeBaseline, "생활");
            Check(found.Where(v => v.File == TutorialFile).ToList(), TutorialBaseline, "튜토리얼(캠페인 담당)");
        }

        const string TutorialFile = "tutorial.json";

        /// <summary>
        /// 자리 사건 첫 묶음 (24.5, 단계 2a): occasions.json의 스토리렛은 모두 onOccasion이고, 문구·말풍선 줄·말풍선 규칙이 있고,
        /// 납득 검사기에 걸리지 않는다(기준 목록에 줄이 없다).
        /// </summary>
        [Test]
        public void OccasionStorylets_RealData_LintCleanWithStringsAndBubbles()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Data");
            var result = DataLoader.LoadAll(dir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            var mine = JsonData.LoadFile<List<StoryletDef>>(Path.Combine(dir, "storylets", "gen_dinner.json")).Select(s => s.Id).ToList();
            CollectionAssert.IsNotEmpty(mine);
            var data = result.Data;
            var problems = new List<string>();
            foreach (var id in mine)
            {
                var s = data.Storylets.Single(x => x.Id == id);
                if (s.Trigger.Type != StoryletTriggers.OnOccasion) problems.Add($"{id}: onOccasion이 아니다");
                foreach (var key in new[] { s.TextKey, "bubble.story." + id })
                    if (!data.Strings.Has(key)) problems.Add($"{id}: 문자열 {key}가 없다");
                if (!data.Balance.Bubbles.Facts.TryGetValue("story." + id, out var rule) || rule.LineKey != "bubble.story." + id)
                    problems.Add($"{id}: balance.json bubbles.facts에 story.{id} 규칙이 없다");
            }
            var lint = StoryletLint.Run(data).Where(v => mine.Contains(v.StoryletId)).Select(v => v.Message);
            problems.AddRange(lint);
            CollectionAssert.IsEmpty(problems);
        }

        [Test]
        public void StoryletPlausibility_BaselineCheck_ComparesCountsPerKey()
        {
            StoryletLintViolation V(string msg) => new StoryletLintViolation("F1", "s", "x.json", null, msg);
            var two = new List<StoryletLintViolation> { V("[F1] 하나"), V("[F1] 둘") };
            Assert.DoesNotThrow(() => Check(two, new[] { "F1 s", "F1 s" }, "시험"));
            Assert.Throws<AssertionException>(() => Check(two, new[] { "F1 s" }, "시험"), "같은 열쇠의 두 번째 위반은 새 위반이다");
            Assert.Throws<AssertionException>(() => Check(two.Take(1).ToList(), new[] { "F1 s", "F1 s" }, "시험"), "기준 목록의 겹친 줄은 낡은 줄이다");
        }

        /// <summary>열쇠마다 위반 수까지 맞춘다(같은 열쇠의 두 번째 위반, 기준 목록의 겹친 줄도 잡는다).</summary>
        static void Check(List<StoryletLintViolation> found, string[] baseline, string what)
        {
            var listed = baseline.GroupBy(k => k, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var fresh = new List<string>();
            var stale = new List<string>();
            foreach (var g in found.GroupBy(v => v.Key, StringComparer.Ordinal))
            {
                listed.TryGetValue(g.Key, out int allowed);
                int n = g.Count();
                if (n > allowed) fresh.AddRange(g.Select(v => v.Message).OrderBy(m => m, StringComparer.Ordinal).Skip(allowed).Select(m => $"{m} (열쇠 '{g.Key}' {n}건, 기준 {allowed}줄)"));
            }
            var counts = found.GroupBy(v => v.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            foreach (var kv in listed)
            {
                counts.TryGetValue(kv.Key, out int n);
                if (n < kv.Value) stale.Add($"{kv.Key} (기준 {kv.Value}줄, 위반 {n}건)");
            }
            CollectionAssert.IsEmpty(fresh, $"{what}: 기준 목록에 없는 새 위반 (17.4). 스토리렛을 고치거나, 까닭을 적어 기준 목록에 올린다");
            CollectionAssert.IsEmpty(stale, $"{what}: 기준 목록의 줄이 위반보다 많다(더는 위반이 아니거나 줄이 겹친다). 그 줄을 지운다");
        }

        // ---------- 인라인 세계 ----------

        static GameData Data(params StoryletDef[] storylets)
        {
            var data = new GameData
            {
                Balance = new BalanceDef(),
                Memories = { new MemoryDef { Id = "Insulted", Emotion = -10 }, new MemoryDef { Id = "Comforted", Emotion = 8 } },
                Motives = { new MotiveDef { Id = "grudge", TargetBias = -1f }, new MotiveDef { Id = "worry", TargetBias = 1f } },
                Interactions = { new InteractionDef { Id = "insult" } },
            };
            data.Storylets.AddRange(storylets);
            data.Storylets.Add(new StoryletDef { Id = "other_story", Trigger = new StoryletTriggerDef { Type = StoryletTriggers.Scheduled, Day = 1 } });
            return data;
        }

        static StoryletDef Story(string id, string trigger = StoryletTriggers.Hourly, string[] conditions = null, string[] effects = null,
                                 float cooldown = 3f, params (string name, string filter)[] roles)
        {
            var s = new StoryletDef
            {
                Id = id, Trigger = new StoryletTriggerDef { Type = trigger, Day = 1, Hour = 8 }, CooldownDays = cooldown,
                Conditions = (conditions ?? new string[0]).ToList(), Effects = (effects ?? new string[0]).ToList(),
            };
            foreach (var (name, filter) in roles) s.Roles.Add(new StoryletRoleDef { Name = name, Filter = filter });
            return s;
        }

        static List<StoryletLintViolation> Lint(params StoryletDef[] s) => StoryletLint.Run(Data(s)).Where(v => v.StoryletId != "other_story").ToList();

        static List<string> Rules(params StoryletDef[] s) => Lint(s).Select(v => v.RuleId).ToList();

        // ---------- F1 사실 이름 ----------

        [Test]
        public void StoryletLint_DaysSinceKnownFacts_Pass()
        {
            var s = Story("ok", conditions: new[] { "daysSince('insult') <= 2 || daysSince('other_story') <= 2 || daysSince('WaveDefended') <= 2" },
                          roles: ("a", "memory(self, 'Insulted')"));
            CollectionAssert.DoesNotContain(Rules(s), StoryletLint.RuleFactName, "상호작용 ID·스토리렛 ID·코드 사실 이름은 알려진 사실이다");
        }

        [Test]
        public void StoryletLint_DaysSinceTypo_FlagsF1()
        {
            var s = Story("typo", conditions: new[] { "daysSince('WaveDefnded') <= 2" }, roles: ("a", "memory(self, 'Insulted')"));
            var v = Lint(s).Single(x => x.RuleId == StoryletLint.RuleFactName);
            StringAssert.Contains("'WaveDefnded'", v.Message);
        }

        [Test]
        public void StoryletLint_OnFactTrigger_ChecksFactName()
        {
            var good = Story("good", StoryletTriggers.OnFact, roles: ("a", "self == fact.actor && memory(self, 'Insulted')"));
            good.Trigger.Fact = "insult";
            var bad = Story("bad", StoryletTriggers.OnFact, roles: ("a", "self == fact.actor && memory(self, 'Insulted')"));
            bad.Trigger.Fact = "insullt";
            var v = Lint(good, bad).Where(x => x.RuleId == StoryletLint.RuleFactName).ToList();
            Assert.AreEqual(1, v.Count);
            Assert.AreEqual("bad", v[0].StoryletId);
        }

        [Test]
        public void StoryletLint_OnFactTriggerFacts_ChecksEachName()
        {
            // trigger.facts의 이름 하나하나도 F1이 본다 (05 5.7, 17.4)
            var s = Story("many", StoryletTriggers.OnFact, roles: ("a", "self == fact.actor && memory(self, 'Insulted')"));
            s.Trigger.Facts.AddRange(new[] { "insult", "WaveDefended", "insullt" });
            var v = Lint(s).Where(x => x.RuleId == StoryletLint.RuleFactName).ToList();
            Assert.AreEqual(1, v.Count, "알려진 이름은 통과하고 틀린 이름 하나만 걸린다");
            StringAssert.Contains("'insullt'", v[0].Message);
        }

        // ---------- N1·N4 근거 항 ----------

        [Test]
        public void StoryletLint_HourlyWithOnlyModifiers_FlagsN1()
        {
            var s = Story("stressed", conditions: new[] { "hour >= 8", "fortress.tension >= 10" }, roles: ("a", "self.stress >= 50 && self.mood < 0"));
            var rules = Rules(s);
            CollectionAssert.Contains(rules, StoryletLint.RuleBasis);
            CollectionAssert.DoesNotContain(rules, StoryletLint.RuleTraitNotBasis, "has가 없으면 N4는 따로 내지 않는다");
        }

        [Test]
        public void StoryletLint_HourlyWithOnlyTrait_FlagsN1AndN4()
        {
            var s = Story("coward", roles: ("a", "has(self, 'coward') && self.stress >= 50"));
            var rules = Rules(s);
            CollectionAssert.Contains(rules, StoryletLint.RuleBasis);
            CollectionAssert.Contains(rules, StoryletLint.RuleTraitNotBasis, "특성은 근거가 아니다 (17.2 N4)");
        }

        [Test]
        public void StoryletLint_HourlyWithBasisTerm_PassesN1()
        {
            foreach (var filter in new[] { "memory(self, 'Insulted') && self.stress >= 50", "self.job != 'none'", "self.grievance >= 5", "self.skill.job >= 2" })
                CollectionAssert.DoesNotContain(Rules(Story("based", roles: ("a", filter))), StoryletLint.RuleBasis, filter);
        }

        /// <summary>
        /// 1판의 N1은 항이 있는지만 본다(17.4): ! 아래, 늘 참인 비교, || 한쪽의 근거 항도 센다. N2와 다르다.
        /// 이 동작을 바꾸면 17.4의 한계 줄과 함께 이 시험을 고친다.
        /// </summary>
        [Test]
        public void StoryletLint_N1BasisUnderNegationOrOr_StillCounts()
        {
            foreach (var filter in new[] { "!memory(self, 'Insulted') && self.stress >= 50", "self.grievance >= 0", "memory(self, 'Insulted') || self.stress > 5" })
                CollectionAssert.DoesNotContain(Rules(Story("loose", roles: ("a", filter))), StoryletLint.RuleBasis, filter);
        }

        [Test]
        public void StoryletLint_OnFactAndScheduledWithoutBasis_PassN1()
        {
            var fact = Story("on_fact", StoryletTriggers.OnFact, roles: ("a", "self.stress >= 50"));
            fact.Trigger.Fact = "insult";
            var sched = Story("sched", StoryletTriggers.Scheduled, roles: ("a", "self.stress >= 50"));
            CollectionAssert.DoesNotContain(Rules(fact, sched), StoryletLint.RuleBasis, "onFact·예약은 계기 자체가 근거다");
        }

        // ---------- N2 대상의 근거 ----------

        static readonly string[] HurtB = { "b.stress += 4", "relation(b, a).affinity -= 4", "addMemory(b, 'Insulted', a)" };

        static StoryletDef Attack(string bFilter) => Story("attack", effects: HurtB, roles: new[] { ("a", "self.stress >= 30 && has(self, 'bigoted')"), ("b", bFilter) });

        [Test]
        public void StoryletLint_TargetBasisLooserThanThreshold_FlagsN2WithMessage()
        {
            var data = Data(Story("whispers", effects: new[] { "target.stress += 4" },
                                  roles: new[] { ("speaker", "has(self, 'bigoted')"), ("target", "relation(speaker, self).affinity <= -10") }));
            var v = StoryletLint.Run(data, new Dictionary<string, string> { ["whispers"] = "stories1.json" }).Single(x => x.RuleId == StoryletLint.RuleTargetBasis);
            Assert.AreEqual("target", v.Role);
            Assert.AreEqual("[N2] stories1.json whispers: 배역 target에게 부정 효과(target.stress += 4)가 가는데 대상 근거가 문턱보다 약하다: "
                            + "relation(speaker, target).affinity <= -10 (필요: -20 이하). 17.2 N2", v.Message);
        }

        [Test]
        public void StoryletLint_TargetBasisAtThreshold_PassesN2()
        {
            CollectionAssert.DoesNotContain(Rules(Attack("relation(a, self).affinity <= -20")), StoryletLint.RuleTargetBasis);
            CollectionAssert.DoesNotContain(Rules(Attack("-25 >= relation(a, self).affinity")), StoryletLint.RuleTargetBasis, "비교 방향을 뒤집어 써도 같다");
        }

        [Test]
        public void StoryletLint_TargetBasisInWrongDirection_FlagsN2()
        {
            var v = Lint(Attack("relation(self, a).affinity <= -30")).Where(x => x.RuleId == StoryletLint.RuleTargetBasis).ToList();
            Assert.AreEqual(1, v.Count, "대상이 나를 싫어하는 것은 내가 대상을 해칠 근거가 아니다");
            Assert.AreEqual("b", v[0].Role);
        }

        [Test]
        public void StoryletLint_TargetBasisFromMemoryMotiveOrJob_PassesN2()
        {
            foreach (var filter in new[] { "memory(a, 'Insulted', self)", "motive(a, 'grudge', self) >= 30", "a.job == self.job" })
                CollectionAssert.DoesNotContain(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_TargetBasisNotNegativeOrNegated_FlagsN2()
        {
            foreach (var filter in new[] { "memory(a, 'Comforted', self)", "motive(a, 'worry', self) > 0", "!memory(a, 'Insulted', self)", "relation(a, self).affinity >= 20" })
                CollectionAssert.Contains(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_TargetBasisWithWrongComparison_FlagsN2()
        {
            foreach (var filter in new[] { "memory(a, 'Insulted', self) == false", "motive(a, 'grudge', self) <= 0", "motive(a, 'grudge', self) >= 0",
                                           "motive(a, 'grudge', self) < 30", "memory(a, 'Insulted', self) != true" })
                CollectionAssert.Contains(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_TargetBasisWithRequiredComparison_PassesN2()
        {
            foreach (var filter in new[] { "memory(a, 'Insulted', self) == true", "true == memory(a, 'Insulted', self)", "motive(a, 'grudge', self) > 5",
                                           "30 <= motive(a, 'grudge', self)" })
                CollectionAssert.DoesNotContain(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_TargetBasisOnOneSideOfOr_FlagsN2()
        {
            foreach (var filter in new[] { "relation(a, self).affinity <= -20 || self.stress >= 10", "self.stress >= 10 || memory(a, 'Insulted', self)" })
                CollectionAssert.Contains(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_TargetBasisOnEveryOrBranch_PassesN2()
        {
            foreach (var filter in new[] { "memory(a, 'Insulted', self) || motive(a, 'grudge', self) >= 30",
                                           "self.stress >= 10 && (relation(a, self).affinity <= -20 || memory(a, 'Insulted', self))" })
                CollectionAssert.DoesNotContain(Rules(Attack(filter)), StoryletLint.RuleTargetBasis, filter);
        }

        [Test]
        public void StoryletLint_EffectsOnActorOrPositive_PassN2()
        {
            var self = Story("self_harm", effects: new[] { "a.stress += 5", "injure(a, 'Light')", "relation(b, a).trust += 3", "b.mood += 5 (1d)" },
                             roles: new[] { ("a", "self.job != 'none' && has(self, 'workaholic')"), ("b", "relation(a, self).affinity >= 10") });
            CollectionAssert.DoesNotContain(Rules(self), StoryletLint.RuleTargetBasis, "첫 배역에게 가거나 좋은 효과는 대상 근거를 요구하지 않는다");
        }

        // ---------- N8 쿨다운 ----------

        [Test]
        public void StoryletLint_HourlyWithoutCooldownOrOnce_FlagsN8()
        {
            var none = Story("spam", cooldown: 0f, roles: ("a", "memory(self, 'Insulted')"));
            var once = Story("one", cooldown: 0f, roles: ("a", "memory(self, 'Insulted')"));
            once.Once = true;
            var sched = Story("sched", StoryletTriggers.Scheduled, cooldown: 0f, roles: ("a", "true"));
            var v = Lint(none, once, sched).Where(x => x.RuleId == StoryletLint.RuleCooldown).Select(x => x.StoryletId).ToList();
            CollectionAssert.AreEqual(new[] { "spam" }, v);
        }

        // ---------- P1 성격 어휘 ----------

        [Test]
        public void StoryletLint_NoPersonalityWord_FlagsP1()
        {
            var plain = Story("plain", roles: ("a", "self.job != 'none' && self.fatigue >= 50"));
            var trait = Story("trait", roles: ("a", "self.job != 'none' && has(self, 'workaholic')"));
            var guide = Story("guide", StoryletTriggers.OnFact, roles: ("a", "true"));
            guide.Trigger.Fact = "insult";
            guide.Tutorial = true;
            var v = Lint(plain, trait, guide).Where(x => x.RuleId == StoryletLint.RulePersonality).Select(x => x.StoryletId).ToList();
            CollectionAssert.AreEqual(new[] { "plain" }, v, "튜토리얼은 예외(05 5.7)");
        }

        [Test]
        public void StoryletLint_OnOccasion_PassesN1AndCountsRecognitionForP1()
        {
            var seeker = Story("seeker", StoryletTriggers.OnOccasion, roles: ("a", "self.recognition >= 0.5 && attended(self, 'dinner', 5) == 0"));
            var bare = Story("bare", StoryletTriggers.OnOccasion, cooldown: 0f, roles: ("a", "occasion.size >= 2"));
            var between = Story("between", StoryletTriggers.OnOccasion, roles: new[] { ("a", "true"), ("b", "daysSinceBetween(a, self, 'Nope') <= 3 && relation(a, self).affinity >= 0") });
            var v = Lint(seeker, bare, between);
            Assert.IsFalse(v.Any(x => x.RuleId == StoryletLint.RuleBasis), "onOccasion은 계기가 근거라 N1을 보지 않는다 (24.4)");
            Assert.IsFalse(v.Any(x => x.StoryletId == "seeker"), string.Join("\n", v.Select(x => x.Message)));
            CollectionAssert.AreEquivalent(new[] { StoryletLint.RuleCooldown, StoryletLint.RulePersonality },
                v.Where(x => x.StoryletId == "bare").Select(x => x.RuleId), "N8·P1은 onFact처럼 본다");
            Assert.IsTrue(v.Any(x => x.StoryletId == "between" && x.RuleId == StoryletLint.RuleFactName && x.Message.Contains("Nope")), "daysSinceBetween의 사실 이름도 F1");
        }

        // ---------- V1 어휘 가름 ----------

        [Test]
        public void StoryletLint_UnclassifiedVocabulary_FlagsV1()
        {
            var s = Story("odd", roles: new[] { ("a", "memory(self, 'Insulted') && self.burden >= 3"), ("b", "valueGap(a, self) >= 2") });
            var v = Lint(s).Where(x => x.RuleId == StoryletLint.RuleVocabulary).ToList();
            Assert.AreEqual(2, v.Count, string.Join("\n", v));
            Assert.IsTrue(v.Any(x => x.Message.Contains("'.burden'")));
            Assert.IsTrue(v.Any(x => x.Message.Contains("'valueGap(...)'")));
        }

        [Test]
        public void StoryletLint_TermTable_CoversStoryletVocabulary()
        {
            var vocab = DslVocabulary.ForStorylets(new GameData(), new[] { "r" }, onFact: true, onOccasion: true);
            var missing = new List<string>();
            foreach (var p in vocab.PathPatterns)
            {
                bool ok = p == "r" ? StoryletLint.ClassifyRolePath("") != null
                    : p.StartsWith("r.", StringComparison.Ordinal) ? StoryletLint.ClassifyRolePath(p.Substring(2)) != null
                    : StoryletLint.ClassifyGlobalPath(p) != null;
                if (!ok) missing.Add(p);
            }
            missing.AddRange(vocab.FunctionNames.Where(f => StoryletLint.ClassifyFunction(f) == null).Select(f => f + "()"));
            CollectionAssert.IsEmpty(missing, "스토리렛 어휘(05 5.7)가 늘었다. StoryletLint의 근거 항 표에 가름을 더한다 (17.4)");
        }

        // ---------- 결정론 ----------

        [Test]
        public void StoryletLint_SameInputTwice_SameListAndOrder()
        {
            StoryletDef[] Make() => new[]
            {
                Story("zeta", cooldown: 0f, roles: ("a", "self.stress >= 50 && has(self, 'coward')")),
                Attack("relation(a, self).affinity <= -5"),
                Story("alpha", conditions: new[] { "daysSince('Nope') <= 1" }, roles: ("a", "self.burden > 1")),
            };
            var first = StoryletLint.Run(Data(Make())).Select(v => v.Message).ToList();
            var second = StoryletLint.Run(Data(Make())).Select(v => v.Message).ToList();
            CollectionAssert.AreEqual(first, second);
            var ordered = StoryletLint.Run(Data(Make())).OrderBy(v => v.StoryletId, StringComparer.Ordinal).ThenBy(v => v.RuleId, StringComparer.Ordinal)
                                     .ThenBy(v => v.Message, StringComparer.Ordinal).Select(v => v.Message).ToList();
            CollectionAssert.AreEqual(ordered, first, "(스토리렛 ID, 규칙 ID, 문장) 서수 순");
            Assert.Greater(first.Count, 4);
        }
    }
}
