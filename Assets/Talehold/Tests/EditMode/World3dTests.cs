using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.Map;
using Talehold.View.World3D;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.Tests
{
    /// <summary>도트 3D 게임 화면 (09 9.17): 좌표, 렌더 크기, 맵 블록, 타일 상자, 주민 그림 고르기, 데이터 검증.</summary>
    public class World3dTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void SettlementCatalogImportsAllResidentRigsAndClips()
        {
            var art = Resources.Load<SettlementArt>("SettlementArt");
            Assert.IsNotNull(art);
            Assert.IsNotNull(art.roof);
            Assert.IsNotNull(art.tree);
            foreach (var body in art.residents.Append(art.enemy))
            {
                Assert.IsNotNull(body.model, body.id);
                Assert.IsNotNull(body.material, body.id);
                Assert.IsNotNull(body.controller, body.id);
                Assert.IsTrue(body.height > 0f);
                Assert.IsTrue(body.controller.animationClips.Length >= 6, body.id);
                if (body.model.name == "Craftsman")
                {
                    var rig = body.model.GetComponentInChildren<Animator>();
                    Assert.IsTrue(rig != null && rig.avatar != null && rig.avatar.isValid && rig.avatar.isHuman, body.id);
                    Assert.IsTrue(body.controller.animationClips.All(c => c.humanMotion), body.id);
                }
            }
        }

        [Test]
        public void TileAndWorldRoundTrip()
        {
            var w = World3dPlan.ToWorld(12, 7, 1.5f);
            Assert.AreEqual(new Vector3(12, 1.5f, -7), w, "북쪽(y 감소)이 +Z");
            Assert.AreEqual(new SimTile(12, 7), World3dPlan.ToTile(w));
            Assert.AreEqual(new SimTile(3, 4), World3dPlan.ToTile(new Vector3(3.4f, 0f, -3.6f)), "칸 가운데에서 반 칸 안은 그 칸");
        }

        [Test]
        public void RenderSizeIsScreenOverScaleAndTexelSized()
        {
            var b = _data.Balance.World3d;
            var (w, h, ortho) = World3dPlan.RenderSize(1920, 1080, 3, b.UnitsPerTexel);
            Assert.AreEqual(640, w);
            Assert.AreEqual(360, h);
            Assert.AreEqual(360 * b.UnitsPerTexel / 2f, ortho, 1e-5f, "세로 칸 수 × 한 칸 크기 = 직교 높이 × 2");
            var scales = new List<int> { 4, 2, 3 };
            Assert.AreEqual(4, World3dPlan.StepScale(scales, 3, 1));
            Assert.AreEqual(4, World3dPlan.StepScale(scales, 4, 1), "목록 끝에서 멈춘다");
            Assert.AreEqual(2, World3dPlan.StepScale(scales, 2, -1));
        }

        [Test]
        public void BlocksCoverWallsTowersAndBuildings()
        {
            var world = NewRun.Create(_data, 12345UL, "first_winter", RunPhase.Life, "first_winter");
            var map = world.Map.Def;
            var layout = MapScenery.Analyze(map, _data.Balance.PlaceholderArt);
            var b = _data.Balance.World3d;
            var blocks = World3dPlan.Blocks(map, layout, b);
            var towers = new HashSet<SimTile>(map.Towers.Select(t => SimTile.From(t.Pos)));

            Assert.AreEqual(layout.Walls.Count(t => !towers.Contains(t)), blocks.Count(x => x.Surface == "castleWall"), "성벽 칸마다 하나 (탑 칸 제외)");
            Assert.AreEqual(map.Towers.Count, blocks.Count(x => x.Surface == "tower"));
            var buildings = blocks.Where(x => x.Surface == "buildingWall").ToList();
            Assert.AreEqual(layout.Buildings.Count, buildings.Count);
            foreach (var (tiles, _) in layout.Buildings)
                Assert.IsTrue(buildings.Any(x => tiles.All(t => x.Area.Contains(new Vector2Int(t.X, t.Y)))), "건물 칸을 모두 감싸는 블록이 있다");
            Assert.IsTrue(buildings.All(x => x.Building && x.Height == b.BuildingHeight));
            Assert.IsTrue(blocks.Where(x => x.Surface == "tower").All(x => x.Height == b.TowerHeight));

            Assert.AreEqual(("ground_cobble", "A9A49C"), World3dPlan.PlaceLook(b, "smithy"), "장소별 바닥·벽 색 (15.2)");
            Assert.AreEqual((b.Tiles["buildingFloor"], (string)null), World3dPlan.PlaceLook(b, "no_such_place"), "없으면 기본 바닥");
        }

        [Test]
        public void FlatsPickOneSurfacePerTile()
        {
            var layout = new MapScenery.Layout();
            var t = new SimTile(2, 3);
            layout.Field.Add(t); layout.Path.Add(t); layout.Paving.Add(t);
            layout.Path.Add(new SimTile(5, 5));
            var flats = World3dPlan.Flats(layout);
            Assert.AreEqual(2, flats.Count);
            Assert.AreEqual("paving", flats.Single(f => f.Tile.Equals(t)).Surface, "돌바닥 > 길 > 밭");
        }

        [Test]
        public void BoxUvsAreFaceSizesInUnits()
        {
            var size = new Vector3(3f, 1.6f, 2f);
            var mesh = TileSurfaces.BuildBox(size);
            Assert.AreEqual(24, mesh.vertexCount);
            var uv = mesh.uv;
            var normals = mesh.normals;
            Vector2 Max(Vector3 n) => Enumerable.Range(0, uv.Length).Where(i => normals[i] == n).Select(i => uv[i]).Aggregate(Vector2.Max);
            Assert.AreEqual(new Vector2(3f, 2f), Max(Vector3.up), "윗면 = 가로 × 세로");
            Assert.AreEqual(new Vector2(3f, 1.6f), Max(Vector3.back), "남쪽 면 = 가로 × 높이");
            Assert.AreEqual(new Vector2(2f, 1.6f), Max(Vector3.right), "동쪽 면 = 세로 × 높이");
            Assert.AreEqual(size, mesh.bounds.size);
        }

        [Test]
        public void ResidentPosePicksColumnByActivity()
        {
            var r = _data.Balance.World3d.Residents;
            Assert.AreEqual(ResidentPose.LieCol, ResidentPose.Column(Talehold.Sim.Characters.Activity.Sleeping, false, false, 0f, r), "잠 → 눕기");
            Assert.AreEqual(ResidentPose.LieCol, ResidentPose.Column(Talehold.Sim.Characters.Activity.Battle, true, true, 0f, r), "쓰러짐이 걷기보다 먼저");
            Assert.AreEqual(ResidentPose.SitCol, ResidentPose.Column(Talehold.Sim.Characters.Activity.Eating, false, false, 0f, r), "식사 → 앉기");
            var walk = Enumerable.Range(0, 40).Select(i => ResidentPose.Column(Talehold.Sim.Characters.Activity.Idle, true, false, i * 0.05f, r)).Distinct().OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(new[] { 2, 3, 4, 5 }, walk, "걷기는 칸 2~5를 돈다");
            var idle = Enumerable.Range(0, 40).Select(i => ResidentPose.Column(Talehold.Sim.Characters.Activity.Working, false, false, i * 0.1f, r)).Distinct().OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(new[] { 0, 1 }, idle, "대기·일은 칸 0·1을 번갈아");
        }

        [Test]
        public void ResidentPoseFacingAndUv()
        {
            var b = _data.Balance.World3d;
            var toCam = -(Quaternion.Euler(0f, b.Yaw, 0f) * Vector3.forward);
            var camRight = Quaternion.Euler(0f, b.Yaw, 0f) * Vector3.right;
            Assert.AreEqual((0, false), ResidentPose.Facing(toCam + camRight * 0.5f, b.Yaw), "카메라 쪽·오른쪽 → 앞 줄, 그대로");
            Assert.AreEqual((0, true), ResidentPose.Facing(toCam - camRight * 0.5f, b.Yaw), "카메라 쪽·왼쪽 → 앞 줄, 뒤집기");
            Assert.AreEqual((1, false), ResidentPose.Facing(-toCam + camRight * 0.5f, b.Yaw), "등 돌림 → 뒤 줄");

            // 방향 여유 (09 9.17): 경계 가까운 축은 직전 값을 유지한다
            float hold = b.Residents.FacingHold;
            Assert.AreEqual((1, false), ResidentPose.Facing(camRight + toCam * 0.05f, b.Yaw, 1, false, hold), "화면 가로 이동: 앞뒤는 직전(뒤) 그대로");
            Assert.AreEqual((0, false), ResidentPose.Facing(camRight + toCam * 0.05f, b.Yaw, 0, false, hold), "화면 가로 이동: 앞뒤는 직전(앞) 그대로");
            Assert.AreEqual((0, true), ResidentPose.Facing(toCam + camRight * 0.05f, b.Yaw, 0, true, hold), "화면 세로 이동: 좌우는 직전(뒤집힘) 그대로");
            Assert.AreEqual((1, true), ResidentPose.Facing(-toCam - camRight, b.Yaw, 0, false, hold), "경계에서 멀면 바로 바뀐다");
            Assert.AreEqual((0, true), ResidentPose.Facing(Vector3.zero, b.Yaw, 0, true, hold), "방향이 없으면 그대로");
            var grid = World3dPlan.ToWorld(1, 1) - World3dPlan.ToWorld(0, 0);
            var (gRow, _) = ResidentPose.Facing(grid, b.Yaw, 1, false, hold);
            Assert.AreEqual(1, gRow, "맵 대각선 (+1,+1) 이동은 화면 가로: 앞뒤 축이 경계라 직전 줄 유지");

            var r = b.Residents;
            var (scale, offset) = ResidentPose.Uv(0, 2, false, r);
            Assert.AreEqual(new Vector2(1f / r.Columns, 1f / r.Rows), scale);
            Assert.AreEqual(new Vector2(2f / r.Columns, 1f - 1f / r.Rows), offset, "줄 0은 텍스처 위쪽");
            var (fs, fo) = ResidentPose.Uv(1, 2, true, r);
            Assert.AreEqual(-1f / r.Columns, fs.x, 1e-6f, "뒤집으면 가로 타일링이 음수");
            Assert.AreEqual(3f / r.Columns, fo.x, 1e-6f);
            Assert.AreEqual(0f, fo.y, 1e-6f, "줄 1은 텍스처 아래쪽");

            var size = ResidentPose.QuadSize(b);
            Assert.AreEqual(r.CellW * b.UnitsPerTexel, size.x, 1e-6f, "그림 1 px = 렌더 한 칸");
            Assert.Greater(size.y, r.CellH * b.UnitsPerTexel, "내려다보는 만큼 세로를 키운다");
        }

        [Test]
        public void HeadIconPrefersBubbleThenEmoteThenActivity()
        {
            var icons = new Dictionary<string, string> { ["Working"] = "일|8C6B45|act_work" };
            var A = Talehold.Sim.Characters.Activity.Working;
            Assert.IsNull(OverlayPlan.HeadIcon(A, true, 10f, 9f, 2.5f, "♥|D95C7A|feed_relation", icons), "말풍선이 있으면 숨긴다");
            var emote = OverlayPlan.HeadIcon(A, false, 10f, 9f, 2.5f, "♥|D95C7A|feed_relation", icons);
            Assert.AreEqual("♥|D95C7A|feed_relation", emote.Value.spec, "감정이 활동보다 먼저");
            Assert.AreEqual(0.4f, emote.Value.rise, 1e-5f, "1초 / 2.5초만큼 떠오른다");
            Assert.AreEqual("일|8C6B45|act_work", OverlayPlan.HeadIcon(A, false, 12f, 9f, 2.5f, "♥|D95C7A|feed_relation", icons).Value.spec, "감정 시간이 지나면 활동");
            Assert.IsNull(OverlayPlan.HeadIcon(Talehold.Sim.Characters.Activity.Idle, false, 12f, -100f, 2.5f, null, icons), "대기는 아이콘 없음");
        }

        [Test]
        public void ValidatorChecksWorld3d()
        {
            Assert.IsTrue(_data.Balance.World3d.Enabled, "3단계까지 옮긴 뒤 기본으로 켠다 (09 9.17)");
            var b = new BalanceDef { World3d = new World3dBalance { DefaultScale = 5 } };
            b.World3d.Scales.AddRange(new[] { 2, 3 });
            b.World3d.Tiles["ground"] = "ground_grass";
            b.World3d.Tints["sky"] = "FFFFFF";
            b.World3d.Residents.Columns = 4;
            b.World3d.Overlay.TailHeight = 0f;
            var data = new GameData { Balance = b };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("world3d.defaultScale", all);
            StringAssert.Contains("'outside' 타일이 없습니다", all);
            StringAssert.Contains("알 수 없는 면 'sky'", all);
            StringAssert.Contains("world3d.residents", all);
            StringAssert.Contains("world3d.overlay", all);
        }
        [Test]
        public void AllCharactersRenderLifeMotionIncludingLateJoiners()
        {
            var world = NewRun.Create(_data, 12345UL, "first_winter", RunPhase.Life, "first_winter");
            var host = new GameObject("Life motion renderer test");
            try
            {
                var sprites = host.AddComponent<ResidentSprites3D>();
                sprites.Build(world, null, _data.Balance.World3d, _data);
                int startingCount = sprites.Count;
                var generator = new Talehold.Sim.Characters.CharacterGenerator(_data);
                foreach (var archetype in _data.Archetypes.Where(a =>
                    world.Characters.All.All(c => c.ArchetypeId != a.Id)).ToArray())
                {
                    var newcomer = generator.Generate(world.Ids.NextCharacter(), archetype,
                        world.Rng[Talehold.Sim.Core.RngStream.Generation]);
                    newcomer.Position = world.Map.Spawn;
                    world.Characters.Add(newcomer);
                }
                Assert.Less(startingCount, world.Characters.All.Count, "새 주민을 포함해 검사");
                var eat = _data.Actions.First(a => a.Motion == "eat");
                foreach (var character in world.Characters.All)
                {
                    character.Action = new Talehold.Sim.AI.ActionState(eat, world.Clock.Tick);
                    character.Action.PerformStartTick = world.Clock.Tick;
                }

                sprites.Refresh(world, 0f, null);

                Assert.AreEqual(12, sprites.Count, "12명 모두 3D 그림 생성");
                foreach (var character in world.Characters.All)
                {
                    Assert.IsNotNull(sprites.PositionOf(character.Id), character.ArchetypeId);
                    var root = host.transform.Find($"Resident {character.Id.Value} {character.Name}");
                    Assert.IsNotNull(root, character.ArchetypeId);
                    var material = root.Find("Sprite").GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.AreSame(Talehold.View.Art.ArtRegistry.Current.CharacterSheet(character.ArchetypeId, "life"),
                        material.GetTexture("_BaseMap"), character.ArchetypeId + " 식사에 life 시트 사용");
                }
            }
            finally
            {
                var materials = new HashSet<Material>(host.GetComponentsInChildren<MeshRenderer>(true)
                    .Select(r => r.sharedMaterial).Where(m => m != null));
                Object.DestroyImmediate(host);
                foreach (var material in materials) Object.DestroyImmediate(material);
            }
        }

    }
}
