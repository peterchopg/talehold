using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.View.Main3D;
using Talehold.View.World3D;
using UnityEngine;

namespace Talehold.Tests.EditMode
{
    /// <summary>Main3D 보는 규칙(09 9.0.12).</summary>
    public sealed class Main3DPlanTests
    {
        static Main3DConfig Config() => Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));

        [Test]
        public void LifeInjury_LimpOverridesMovementAndNormalGaitReturnsOnRecovery()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var motions = data.Motions;
            var state = new MotionState { Walking = true, MoveMotion = "carry", Injury = (int)InjuryLevel.Light };
            Assert.AreEqual("limp", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            state.Injury = (int)InjuryLevel.Severe;
            Assert.AreEqual("limp", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            state.Injury = (int)InjuryLevel.None;
            Assert.AreEqual("carry", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            state.MoveMotion = null;
            state.Gait = "limp";
            Assert.AreEqual("limp", Main3DPlan.ResidentLifeMotion(state, motions, _ => true), "영구 걸음은 회복 뒤에도 남는다");
        }

        [Test]
        public void LifeInjury_SevereIdleAndDyingAreDistinctAndKeepTreatmentPose()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var motions = data.Motions;
            var state = new MotionState { Injury = (int)InjuryLevel.Severe };
            Assert.AreEqual("hurt", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            state.Action = "lie";
            Assert.AreEqual("lie", Main3DPlan.ResidentLifeMotion(state, motions, _ => true), "치료 대기와 수면 자세를 보호한다");
            state.Action = null;
            state.Interaction = "talk";
            Assert.AreEqual("talk", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            state.Down = true;
            state.DownFor = float.MaxValue;
            state.Injury = (int)InjuryLevel.Dying;
            Assert.AreEqual("lie", Main3DPlan.ResidentLifeMotion(state, motions, _ => true));
            var config = new Main3DConfig();
            Assert.AreEqual("중상", Main3DPlan.InjuryBadgeLabel(InjuryLevel.Severe, config));
            Assert.AreEqual("빈사", Main3DPlan.InjuryBadgeLabel(InjuryLevel.Dying, config));
            Assert.IsNull(Main3DPlan.InjuryBadgeLabel(InjuryLevel.Light, config));
            Assert.IsNull(Main3DPlan.InjuryBadgeLabel(InjuryLevel.None, config));
        }

        [Test]
        public void GroundOf_FieldPathInsideOutside()
        {
            var layout = new MapScenery.Layout();
            layout.Inside.Add(new Tile(1, 1)); layout.Inside.Add(new Tile(2, 1)); layout.Inside.Add(new Tile(3, 1));
            layout.Path.Add(new Tile(2, 1));
            layout.Field.Add(new Tile(3, 1));
            Assert.AreEqual(Main3DPlan.Grass, Main3DPlan.GroundOf(new Tile(1, 1), layout, 8, 8));
            Assert.AreEqual(Main3DPlan.Dirt, Main3DPlan.GroundOf(new Tile(2, 1), layout, 8, 8));
            Assert.AreEqual(Main3DPlan.Soil, Main3DPlan.GroundOf(new Tile(3, 1), layout, 8, 8));
            Assert.AreEqual(Main3DPlan.DarkGrass, Main3DPlan.GroundOf(new Tile(5, 5), layout, 8, 8), "성 밖");
            Assert.AreEqual(Main3DPlan.DarkGrass, Main3DPlan.GroundOf(new Tile(-1, 0), layout, 8, 8), "맵 밖");
            Assert.AreEqual(Main3DPlan.Grass, Main3DPlan.GroundOf(new Tile(5, 5), layout, 8, 8, new HashSet<Tile> { new Tile(5, 5) }), "건물 벽 칸");
        }

        [Test]
        public void ModelOf_FallsBackToSpecies()
        {
            var cfg = Config();
            bool Has(string id) => id == "garon" || id == "bron" || id == "mira";
            Assert.AreEqual("garon", Main3DPlan.ModelOf("garon", "orc", Has, cfg.Species, cfg.defaultModel));
            Assert.AreEqual("garon", Main3DPlan.ModelOf("gruk", "orc", Has, cfg.Species, cfg.defaultModel));
            Assert.AreEqual("bron", Main3DPlan.ModelOf("oswald", "dwarf", Has, cfg.Species, cfg.defaultModel));
            Assert.AreEqual("mira", Main3DPlan.ModelOf("riel", "elf", Has, cfg.Species, cfg.defaultModel));
            Assert.AreEqual("mira", Main3DPlan.ModelOf("x", "unknown_race", Has, cfg.Species, cfg.defaultModel));
        }

        [Test]
        public void Config_EveryMotionMapsToKnownClip()
        {
            var cfg = Config();
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(data.IsValid, string.Join("\n", data.Errors.Select(e => e.ToString())));
            var known = new HashSet<string>(cfg.motionClips.Select(c => c.state));
            Assert.IsTrue(known.Contains(cfg.defaultClip), "기본 상태가 motionClips에 있어야");
            foreach (var m in data.Data.Motions.Motions)
                Assert.IsTrue(known.Contains(Main3DPlan.Lookup(cfg.Clips, m.Id, cfg.defaultClip)), m.Id);
            Assert.AreEqual("Walk", Main3DPlan.Lookup(cfg.Clips, "walk", cfg.defaultClip));
            Assert.AreEqual("Run", Main3DPlan.Lookup(cfg.Clips, "run", cfg.defaultClip));
            Assert.AreEqual(cfg.defaultClip, Main3DPlan.Lookup(cfg.Clips, "no_such_motion", cfg.defaultClip));
            Assert.AreNotEqual("Lie", Main3DPlan.Lookup(cfg.Clips, "sit", cfg.defaultClip), "앉기는 의자 없이도 바닥에 닿는 자세");
        }

        [Test]
        public void Config_EveryMotionClipHasAnim()
        {
            var cfg = Config();
            Assert.IsNotEmpty(cfg.motionClips);
            foreach (var m in cfg.motionClips)
                Assert.IsTrue(File.Exists($"Assets/Art3D/Trial2/Motions/{m.file}.anim"), "동작 없음: " + m.file + " (" + m.source + ")");
        }

        [Test]
        public void Config_EveryFacilityHasFacadeEntry()
        {
            var cfg = Config();
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            foreach (var f in data.Data.Facilities.Values.SelectMany(l => l))
                Assert.IsTrue(cfg.Facades.ContainsKey(f.Id), "view3d.json facades에 없음: " + f.Id);
        }

        [Test]
        public void WallRuns_GroupsStraightLines()
        {
            var walls = new HashSet<Tile>();
            for (int x = 0; x < 6; x++) walls.Add(new Tile(x, 0)); // 가로 6
            for (int y = 1; y < 5; y++) walls.Add(new Tile(0, y));  // 세로 4 (모서리는 가로에 속함)
            var runs = Main3DPlan.WallRuns(walls);
            Assert.AreEqual(2, runs.Count);
            Assert.IsTrue(runs.Any(r => r.horizontal && r.length == 6));
            Assert.IsTrue(runs.Any(r => !r.horizontal && r.length == 4 && r.start.Equals(new Tile(0, 1))));
            Assert.AreEqual(walls.Count, runs.Sum(r => r.length), "모든 성벽 칸이 한 번씩");
        }

        [Test]
        public void Sun_LowAutumnAndLamps()
        {
            for (float h = 0; h < 24; h += 0.5f)
            {
                var (elev, _, _) = Main3DPlan.Sun(h);
                Assert.LessOrEqual(elev, 45.01f);
            }
            Assert.IsTrue(Main3DPlan.LampsOn(20f));
            Assert.IsFalse(Main3DPlan.LampsOn(12f));
        }

        [Test]
        public void Bands_StressAndLoyaltyLabelsFollowSpecTable()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            var hud = data.Balance.Hud;
            string Stress(float v) => data.Strings.Get("hud.stress." + Talehold.View.Ui.Bands.Of(hud.StressBands, v));
            string Loyalty(float v) => data.Strings.Get("hud.loyalty." + Talehold.View.Ui.Bands.Of(hud.LoyaltyBands, v));
            // 07 7.4 표
            Assert.AreEqual("안정", Stress(29)); Assert.AreEqual("긴장", Stress(30)); Assert.AreEqual("위태", Stress(60));
            Assert.AreEqual("한계", Stress(70)); Assert.AreEqual("붕괴 직전", Stress(90));
            Assert.AreEqual("반감", Loyalty(19)); Assert.AreEqual("불신", Loyalty(20)); Assert.AreEqual("보통", Loyalty(40));
            Assert.AreEqual("신뢰", Loyalty(60)); Assert.AreEqual("충심", Loyalty(80));
        }

        [Test]
        public void FrameMesh_HugsTileRectFacingUp()
        {
            var m = Main3DPlan.FrameMesh(new RectInt(4, 6, 3, 2), 0.2f);
            var b = m.bounds;
            Assert.AreEqual(3.5f, b.min.x, 1e-4f); Assert.AreEqual(6.5f, b.max.x, 1e-4f);   // 칸 4~6의 바깥 가장자리
            Assert.AreEqual(-7.5f, b.min.z, 1e-4f); Assert.AreEqual(-5.5f, b.max.z, 1e-4f); // 칸 6~7 → z −5.5 ~ −7.5
            foreach (var n in m.normals) Assert.Greater(n.y, 0.99f, "위를 본다");
            Assert.AreEqual(24, m.triangles.Length, "네 변 = 사각형 8개");
        }

        [Test]
        public void FurnitureYaw_FacesFirstSeat()
        {
            Assert.AreEqual(0f, Main3DPlan.FurnitureYaw(null), "자리 없으면 남쪽");
            Assert.AreEqual(180f, Main3DPlan.FurnitureYaw(new[] { 0, -1 }), "자리가 북쪽(모루 뒤에 선다)");
            Assert.AreEqual(270f, Main3DPlan.FurnitureYaw(new[] { 1, 0 }), "자리가 동쪽");
            Assert.AreEqual(90f, Main3DPlan.FurnitureYaw(new[] { -1, 0 }), "자리가 서쪽");
            Assert.AreEqual(0f, Main3DPlan.FurnitureYaw(new[] { 0, 1 }), "자리가 남쪽");
        }

        [Test]
        public void Config_FurnitureModelsAreKnownTypes()
        {
            var cfg = Config();
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            foreach (var kv in cfg.FurnitureModels)
                Assert.IsTrue(data.Furniture.Any(f => f.Id == kv.Key), "furniture.json에 없는 가구 종류: " + kv.Key);
        }

        [Test]
        public void ShellMesh_WallsSkipDoorsAndStayLow()
        {
            var def = new BuildingDef { Place = "test", Rect = new[] { 0, 0, 4, 3 }, Doors = new List<int[]> { new[] { 1, 2 } } };
            var m = Main3DPlan.ShellMesh(def, 0.5f, 0.3f);
            Assert.Greater(m.vertexCount, 0);
            Assert.AreEqual(0.5f, m.bounds.max.y, 1e-4f, "허리 높이");
            Assert.AreEqual(0f, m.bounds.min.y, 1e-4f);
            // 문 칸(1,2) 위에는 벽 꼭짓점이 없다: 문 칸 가운데 근처(x 0.85~1.15, z −2)에 점이 없어야
            foreach (var v in m.vertices)
                Assert.IsFalse(v.x > 0.85f && v.x < 1.15f && Mathf.Abs(v.z + 2f) < 0.1f, "문 칸은 비운다");
            var f = Main3DPlan.FloorMesh(def, 0.03f);
            Assert.AreEqual(-0.5f, f.bounds.min.x, 1e-4f); Assert.AreEqual(3.5f, f.bounds.max.x, 1e-4f);
        }

        [Test]
        public void RingMesh_ThinAnnulusFacingUp()
        {
            var m = Main3DPlan.RingMesh(0.38f, 0.46f, 48);
            Assert.AreEqual(96, m.vertexCount);
            foreach (var v in m.vertices)
            {
                float r = new Vector2(v.x, v.z).magnitude;
                Assert.IsTrue(Mathf.Abs(r - 0.38f) < 1e-4f || Mathf.Abs(r - 0.46f) < 1e-4f, "안·바깥 반지름에만 점");
                Assert.AreEqual(0f, v.y, 1e-6f);
            }
            foreach (var n in m.normals) Assert.Greater(n.y, 0.99f, "위를 본다");
        }

        [Test]
        public void CenterOf_TileCentersOnIntegers()
        {
            var c = Main3DPlan.CenterOf(new RectInt(4, 6, 3, 2));
            Assert.AreEqual(new Vector3(5f, 0f, -6.5f), c);
        }

        [Test]
        public void UiTheme_ConfigPaletteOverridesAndResets()
        {
            var cfg = Config();
            var parchmentNavy = Talehold.View.Ui.UiTheme.Navy;
            var parchmentInk = Talehold.View.Ui.UiTheme.Ink;
            try
            {
                Talehold.View.Ui.UiTheme.Use(cfg.uiTheme.Select(p => (p.key, p.value)).Append(("NoSuchColor", "FF0000")),
                    Talehold.View.Ui.UiTheme.HudStyle.Estate, cfg.uiTitleFonts);
                Assert.IsTrue(Talehold.View.Ui.UiTheme.Estate, "Main3D는 장원 양식");
                Assert.AreNotEqual(parchmentNavy, Talehold.View.Ui.UiTheme.Navy, "남색 띠 색이 덮어써져야");
                Assert.Less(Talehold.View.Ui.UiTheme.Ink.grayscale, Talehold.View.Ui.UiTheme.Parchment.grayscale, "상아 판 위 짙은 글자");
                Assert.Greater(Talehold.View.Ui.UiTheme.BarInk.grayscale, Talehold.View.Ui.UiTheme.Navy.grayscale, "남색 띠 위 밝은 글자");
            }
            finally { Talehold.View.Ui.UiTheme.ResetPalette(); }
            Assert.IsFalse(Talehold.View.Ui.UiTheme.Estate, "다른 장면은 양피지 양식으로");
            Assert.AreEqual(parchmentInk, Talehold.View.Ui.UiTheme.Ink, "다른 장면은 양피지로 돌아와야");
        }
    }
}
