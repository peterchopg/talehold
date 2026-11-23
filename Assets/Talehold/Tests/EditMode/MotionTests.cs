using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>주민 동작 (09 9.18): motions.json·연결 필드·검증기(단계 1), MotionPlan 고르기(단계 2).</summary>
    public class MotionTests
    {
        static GameData _data;
        static MotionsDef M => _data.Motions;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static readonly HashSet<string> BaseOnly = new HashSet<string> { "idle", "walk", "sit", "lie" };
        static bool Base(string id) => BaseOnly.Contains(id);
        static bool All(string id) => true;

        [Test]
        public void LifeSheetRequiresEveryFrameAndFallsBackWhenOneIsEmpty()
        {
            var registry = ScriptableObject.CreateInstance<Talehold.View.Art.ArtRegistry>();
            var tex = new Texture2D(256, 192);
            tex.SetPixels(new Color[256 * 192]);
            for (int col = 0; col < 3; col++) tex.SetPixel(col * 32 + 10, 191, Color.white);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, 256, 192), Vector2.zero);
            registry.SetEntries(new[] { new Talehold.View.Art.ArtRegistry.Entry
                { Kind = Talehold.View.Art.ArtKind.Character, Id = "bron", Variant = "life", Sprite = sprite } });
            var atlas = new ResidentMotion(registry, "bron", M, 8);
            Assert.IsTrue(atlas.Has("strike_baked"), "life 시트의 망치질 (9.18.11 이행)");
            Assert.IsFalse(atlas.Has("strike"), "work 시트가 없으면 새 망치질은 없다");
            Assert.IsFalse(atlas.Has("eat"));
            Assert.AreSame(tex, registry.CharacterSheet("bron", "life"));
            Assert.IsNull(registry.CharacterSheet("bron", "social"));
            tex.SetPixel(42, 191, Color.clear);
            tex.Apply();
            atlas = new ResidentMotion(registry, "bron", M, 8);
            Assert.IsFalse(atlas.Has("strike_baked"), "중간 프레임이 비면 동작 전체를 대신한다");
            Assert.AreEqual("idle", MotionPlan.Resolve("strike", M, atlas.Has));
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(registry);
        }

        [Test]
        public void FourRowSheetUvSelectsBottomRowAndMirrorsInsideCell()
        {
            var (scale, offset) = ResidentPose.Uv(3, 7, true, 8, 4);
            Assert.AreEqual(new Vector2(-0.125f, 0.25f), scale);
            Assert.AreEqual(new Vector2(1f, 0f), offset);
        }

        [Test]
        public void LivingStateUsesPerformingActionAndStopsCompletedWork()
        {
            var world = Talehold.Sim.Run.NewRun.Create(_data, 12345UL, "first_winter", Talehold.Sim.Run.RunPhase.Life, "first_winter");
            var c = world.Characters.All.First(x => x.ArchetypeId == "bron");
            var def = _data.Actions.Find(a => a.MotionFrom == MotionSources.Job);
            c.Action = new Talehold.Sim.AI.ActionState(def, world.Clock.Tick);
            Assert.IsNull(ResidentMotion.State(world, c, _data, false).Action, "도착 전에는 일하지 않는다");
            c.Action.PerformStartTick = world.Clock.Tick;
            Assert.AreEqual("strike", ResidentMotion.State(world, c, _data, false).Action);
            c.Action.Completed = true;
            Assert.IsNull(ResidentMotion.State(world, c, _data, false).Action);
            c.Status = Talehold.Sim.Characters.CharacterStatus.Away;
            Assert.IsTrue(ResidentMotion.State(world, c, _data, false).Hidden);
        }

        // ---------- 단계 1: 데이터 ----------

        [Test]
        public void MotionsLoadWithSpecList()
        {
            var ids = M.Motions.Select(x => x.Id).ToList();
            foreach (var id in new[] { "idle", "walk", "run", "sit", "lie", "strike", "dig", "stir", "serve", "tend", "eat", "drink", "carry", "limp",
                                       "talk", "shout", "punch", "reach", "cheer", "mourn", "slump", "sway", "refuse", "salute",
                                       "guard", "attack", "practice", "hurt", "fall", "tremble", "pray", "saw", "build" })
                CollectionAssert.Contains(ids, id, "9.18.2 동작 목록 (v2)");
            Assert.AreEqual(6, M.Sheets.Count, "base·life·social·battle·craft·work (9.18.4 v2, 9.18.11)");
            Assert.AreEqual("_sheet", M.Sheets["base"].Suffix, "기존 시트를 그대로 쓴다");
        }

        [Test]
        public void LinkFieldsFollowSpecTable()
        {
            Assert.AreEqual("strike", _data.Job("smith").WorkMotion);
            Assert.AreEqual("stir", _data.Job("cook").WorkMotion);
            Assert.AreEqual("dig", _data.Job("farmer").WorkMotion);
            Assert.AreEqual("practice", _data.Skills.Find(s => s.Id == "melee").TrainMotion);
            Assert.AreEqual("limp", _data.Traits.Find(t => t.Id == "limp").Gait);
            Assert.AreEqual(MotionSources.Job, _data.Actions.Find(a => a.Id == "L1_Work").MotionFrom);
            Assert.AreEqual("run", _data.Actions.Find(a => a.Id == "B7_Flee").MoveMotion);
            var brawl = _data.Interaction("brawl");
            Assert.AreEqual("punch", brawl.Motion);
            Assert.AreEqual("punch", brawl.TargetMotion);
            Assert.AreEqual("refuse", _data.Interaction("insult").TargetMotion);
        }

        [Test]
        public void EveryMotionFallsBackToBaseSheet()
        {
            foreach (var d in M.Motions)
                Assert.IsTrue(BaseOnly.Contains(MotionPlan.Drawn(M.Motion(MotionPlan.Resolve(d.Id, M, Base)), M).Id),
                    $"'{d.Id}'는 base 시트만 있어도 그릴 수 있어야 한다 (9.18.1 fallback)");
        }

        [Test]
        public void ValidatorCatchesBadMotions()
        {
            var m = new MotionsDef();
            m.Sheets["base"] = new MotionSheetDef { Suffix = "_sheet", Rows = 2 };
            m.Motions.Add(new MotionDef { Id = "idle", Sheet = "base", Front = new MotionCellDef(), Frames = 2, Fps = 1 });
            m.Motions.Add(new MotionDef { Id = "wide", Sheet = "base", Front = new MotionCellDef { Row = 0, Col = 6 }, Frames = 4, Fps = 1, Fallback = "idle" });
            m.Motions.Add(new MotionDef { Id = "a", Sheet = "base", Front = new MotionCellDef(), Frames = 1, Fps = 1, Fallback = "b" });
            m.Motions.Add(new MotionDef { Id = "b", Sheet = "base", Front = new MotionCellDef(), Frames = 1, Fps = 1, Fallback = "a" });
            m.Motions.Add(new MotionDef { Id = "ghost", Sheet = "nope", Front = new MotionCellDef(), Frames = 1, Fps = 1, Fallback = "idle" });
            m.Motions.Add(new MotionDef { Id = "grip", Sheet = "base", Front = new MotionCellDef(), Frames = 1, Fps = 1, Holds = "shield", Fallback = "idle" });
            m.Motions.Add(new MotionDef { Id = "echo", Like = "run2", Fallback = "idle" });
            m.Motions.Add(new MotionDef { Id = "hit", Sheet = "base", Front = new MotionCellDef(), Frames = 2, Fps = 1, Loop = false, HitFrame = 2, Fallback = "idle" });
            m.EmotionIdles["bored"] = "idle";
            var data = new GameData { Balance = new BalanceDef(), Motions = m };
            data.Jobs.Add(new JobDef { Id = "smith", WorkMotion = "hammer" });
            data.Actions.Add(new ActionDef { Id = "L1_Work", MotionFrom = "boss" });
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("동작 'wide': 칸", all);
            StringAssert.Contains("fallback이 순환합니다", all);
            StringAssert.Contains("시트 'nope'가 없습니다", all);
            StringAssert.Contains("holds 'shield'", all);
            StringAssert.Contains("like 'run2'가 없습니다", all);
            StringAssert.Contains("hitFrame", all);
            StringAssert.Contains("알 수 없는 감정 'bored'", all);
            StringAssert.Contains("동작 'hammer'가 motions.json에 없습니다", all);
            StringAssert.Contains("motionFrom 'boss'", all);
            StringAssert.Contains("defaults.walk", all);
        }

        // ---------- 단계 2: MotionPlan ----------

        [Test]
        public void PriorityDownMomentaryInteractionWalkActionEmotion()
        {
            var s = new MotionState { Down = true, DownFor = 0f, Momentary = "hurt", Interaction = "talk", Walking = true, Action = "strike", Emotion = EmotionIds.Fear };
            Assert.AreEqual("fall", MotionPlan.Choose(s, M, All), "쓰러짐이 먼저");
            s.DownFor = 10f;
            Assert.AreEqual("lie", MotionPlan.Choose(s, M, All), "쓰러지기가 끝나면 눕기");
            s.Down = false;
            Assert.AreEqual("hurt", MotionPlan.Choose(s, M, All), "순간 동작");
            s.MomentaryFor = 10f;
            Assert.AreEqual("talk", MotionPlan.Choose(s, M, All), "순간 동작이 끝나면 상호작용");
            s.Interaction = null;
            Assert.AreEqual("walk", MotionPlan.Choose(s, M, All), "걷는 중");
            s.Walking = false;
            Assert.AreEqual("strike", MotionPlan.Choose(s, M, All), "행동");
            s.Action = null;
            Assert.AreEqual("tremble", MotionPlan.Choose(s, M, All), "감정 대기");
            s.Emotion = EmotionIds.Joy;
            Assert.AreEqual("cheerful", MotionPlan.Choose(s, M, All), "기쁨 대기(09 9.18 감정 대기, 2026-11-23)");
            s.Emotion = "no_such_emotion";
            Assert.AreEqual("idle", MotionPlan.Choose(s, M, All), "없는 감정은 대기");
            s.Hidden = true;
            Assert.IsNull(MotionPlan.Choose(s, M, All), "숨김");
        }

        [Test]
        public void WalkingGaitOrder()
        {
            var s = new MotionState { Walking = true, Injury = 1 };
            Assert.AreEqual("limp", MotionPlan.Choose(s, M, All), "경상 이상이면 절뚝");
            s.Injury = 0; s.Gait = "limp";
            Assert.AreEqual("limp", MotionPlan.Choose(s, M, All), "특성 걸음");
            s.MoveMotion = "run";
            Assert.AreEqual("run", MotionPlan.Choose(s, M, All), "행동이 정한 걸음이 먼저");
            s.MoveMotion = null; s.Gait = null;
            Assert.AreEqual("walk", MotionPlan.Choose(s, M, All));
        }

        [Test]
        public void MissingSheetsFallBack()
        {
            Assert.AreEqual("idle", MotionPlan.Choose(new MotionState { Action = "strike" }, M, Base), "life 시트가 없으면 대기");
            Assert.AreEqual("sit", MotionPlan.Choose(new MotionState { Action = "eat" }, M, Base), "먹기 → 앉기");
            Assert.AreEqual("walk", MotionPlan.Choose(new MotionState { Walking = true, Injury = 2 }, M, Base), "절뚝 → 걷기");
            Assert.AreEqual("lie", MotionPlan.Choose(new MotionState { Down = true }, M, Base), "쓰러지기 그림이 없으면 바로 눕기");
            Assert.AreEqual("run", MotionPlan.Choose(new MotionState { Walking = true, MoveMotion = "run" }, M, Base), "달리기는 걷기 칸을 쓴다");
            Assert.AreEqual("idle", MotionPlan.Resolve("nothing", M, All), "없는 ID는 대기");
        }

        [Test]
        public void FramesAndCells()
        {
            var walk = M.Motion("walk");
            Assert.AreEqual(0, MotionPlan.Frame(walk, M, 0f, 0f));
            Assert.AreEqual(1, MotionPlan.Frame(walk, M, 1f / 8f + 0.01f, 0f), "8 fps");
            Assert.AreEqual(0, MotionPlan.Frame(walk, M, 4f / 8f + 0.01f, 0f), "4칸을 돈다");
            var run = M.Motion("run");
            Assert.AreEqual(1, MotionPlan.Frame(run, M, 1f / 12.8f + 0.01f, 0f), "달리기는 ×1.6");
            Assert.AreEqual(("base", 1, 3), MotionPlan.Cell(run, M, true, 1), "달리기는 걷기의 뒤 줄 칸");

            var attack = M.Motion("attack");
            Assert.AreEqual(2, MotionPlan.Frame(attack, M, 99f, 5f), "1회 동작은 마지막 칸에서 멈춘다");
            Assert.AreEqual(0.5f, MotionPlan.Duration(attack, M), 1e-4f, "3칸 ÷ 6 fps");
            var practice = M.Motion("practice");
            Assert.AreEqual(0, MotionPlan.Frame(practice, M, 0f, 99f), "훈련은 마지막 칸에 멈추지 않는다");
            Assert.AreEqual(1, MotionPlan.Frame(practice, M, 1f / 3f + 0.01f, 99f));
            Assert.AreEqual(0, MotionPlan.Frame(practice, M, 1f + 0.01f, 99f), "훈련은 세 칸을 반복한다");
            Assert.AreEqual(1f, MotionPlan.Duration(practice, M), 1e-4f);
            Assert.AreEqual(("work", 0, 4), MotionPlan.Cell(practice, M, false, 1), "훈련은 두 손 찌르기 그림");
            Assert.AreEqual(("work", 1, 4), MotionPlan.Cell(practice, M, true, 1));
            float start = MotionPlan.StartForHit(attack, M, 10f);
            Assert.AreEqual(attack.HitFrame, MotionPlan.Frame(attack, M, 0f, 10f - start), "맞는 칸이 사실 시각에 온다");

            var stir = M.Motion("stir");
            Assert.IsFalse(MotionPlan.HasBack(stir, M));
            Assert.AreEqual(MotionPlan.Cell(stir, M, false, 1), MotionPlan.Cell(stir, M, true, 1), "앞만 그린 동작은 뒤를 볼 때도 앞 줄");
            Assert.AreEqual(("social", 1, 2), MotionPlan.Cell(M.Motion("shout"), M, true, 0));
        }

        [Test]
        public void ActionAndInteractionLinks()
        {
            var work = _data.Actions.Find(a => a.Id == "L1_Work");
            var train = _data.Actions.Find(a => a.Id == "L2_Train");
            var melee = _data.Skills.Find(s => s.Id == "melee");
            Assert.AreEqual("strike", MotionPlan.ActionMotion(work, _data.Job("smith"), melee), "일은 직무 동작");
            Assert.AreEqual("practice", MotionPlan.ActionMotion(train, _data.Job("smith"), melee), "훈련은 훈련 기술 동작");
            Assert.IsNull(MotionPlan.ActionMotion(work, _data.Job("none"), null), "무직은 동작 없음 → 감정 대기");
            Assert.AreEqual("eat", MotionPlan.ActionMotion(_data.Actions.Find(a => a.Id == "L3_Eat"), null, null));
            var insult = _data.Interaction("insult");
            Assert.AreEqual("shout", MotionPlan.InteractionMotion(insult, true));
            Assert.AreEqual("refuse", MotionPlan.InteractionMotion(insult, false));
        }
    }
}
