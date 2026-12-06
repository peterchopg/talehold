using System;
using System.Collections;
using System.IO;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 빌드 확인용 자동 캡처(09 9.0.12). 실행 인수 `-main3dShot <폴더>`가 있을 때만 동작한다:
    /// 몇 초 돌린 뒤 기본·가까이·멀리를 찍고, 시계를 저녁까지 돌려 밤을 찍고, 끝낸다. 인수가 없으면 아무것도 하지 않는다.
    /// 시작 화면(22.3)은 건너뛰고 바로 판에 들어간다(저장이 있으면 이어하고 없으면 인스펙터 기본값의 새 판).
    /// `-main3dShotFront`를 함께 주면 건너뛰지 않고 시작 화면 한 장만 찍는다. `-main3dShotSmoke`는 빌드 확인용 짧은 묶음이다.
    /// 저장·프로필을 읽고 쓴다. 사용자의 것을 지키려면 `python Tools/agent/unity.py smoke`로 돌린다(docs/process/testing.md).
    /// </summary>
    public sealed class Main3DAutoShot : MonoBehaviour
    {
        string _dir;
        bool _front;

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-main3dShot");
            if (i < 0 || i + 1 >= args.Length) { enabled = false; return; }
            _dir = args[i + 1];
            Directory.CreateDirectory(_dir);
            Application.runInBackground = true; // 창이 뒤에 있어도 멈추지 않고 끝까지 찍는다
            _front = Array.IndexOf(args, "-main3dShotFront") >= 0;
            // 세계를 먼저 만들어 두면 부트스트랩이 시작 화면 없이 게임 화면을 짓는다(SimRunner.Awake가 먼저 돈다)
            if (!_front) GetComponent<SimRunner>().Begin();
            StartCoroutine(Run());
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }

        IEnumerator Run()
        {
            var boot = GetComponent<Main3DBootstrap>();
            while (boot.CameraRig == null) yield return null;
            if (_front) // 시작 화면 (22.3): 처음 켰을 때 보이는 모습 한 장. 세계는 아직 없다
            {
                yield return new WaitForSecondsRealtime(5f);
                yield return Shot("front_menu");
                Application.Quit();
                yield break;
            }
            var runner = boot.Runner;
            runner.SpeedIndex = 2;
            yield return new WaitForSecondsRealtime(6f);
            // 낮 장면: 다음 오전 10시까지 틱을 직접 돌린다(저장을 이어 받아 밤에 시작해도 낮을 찍는다)
            runner.Paused = true;
            for (int k = (10 * 60 - runner.World.Clock.MinuteOfDay + 24 * 60) % (24 * 60); k > 0; k--) runner.World.Tick();
            runner.Paused = false;
            yield return new WaitForSecondsRealtime(4f);
            var cam = boot.CameraRig;
            var start = runner.World.Map.Def.Spawn ?? new[] { 32, 32 };
            var center = World3D.World3dPlan.ToWorld(start[0], start[1]);
            cam.Target = center; cam.Yaw = 25; cam.SetZoom01(cam.DefaultZoom01);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("build_default");
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotSmoke") >= 0)
            {
                yield return SmokeShots(boot, cam, center);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotSleep") >= 0)
            {
                yield return SleepShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotTrain") >= 0)
            {
                yield return TrainShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotHeld") >= 0)
            {
                yield return HeldShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotWhy") >= 0)
            {
                yield return WhyShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotMarket") >= 0)
            {
                yield return MarketShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotMaterial") >= 0)
            {
                yield return MaterialShots(boot, cam);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dShotLord") >= 0)
            {
                yield return LordShots(boot, cam);
                Application.Quit();
                yield break;
            }
            // 야외 시설(09 9.0.12 가구): 훈련소·시장·밭의 가구 가운데를 낮에 가까이(멈춘 채)
            runner.Paused = true;
            foreach (var place in new[] { "training_ground", "market", "farm" })
            {
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (var f in runner.World.Map.Def.Furniture)
                    if (f.Place == place && f.Pos != null && f.Pos.Length >= 2) { sum += World3D.World3dPlan.ToWorld(f.Pos[0], f.Pos[1]); n++; }
                if (n == 0) continue;
                cam.Target = sum / n; cam.SetZoom01(0.28f);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("build_place_" + place);
                // 재고 그릇(21.5 묶음 3): 시장 식량 재고 0 → 5 → 15 → 30 (보기만 바꾼다)
                if (place == "market")
                {
                    foreach (var amount in new[] { 0, 5, 15, 30 })
                    {
                        boot.MapView.PreviewStock("food", amount);
                        boot.MapView.UpdateStock(runner.World);
                        yield return new WaitForSecondsRealtime(0.4f);
                        yield return Shot("stock_market_" + amount);
                    }
                    boot.MapView.PreviewStock("food", null);
                }
            }
            // 술 재고: 선술집 카운터 빈 모습 ↔ 잔·술통
            var tavernAt = boot.FacilityCenter("tavern");
            if (tavernAt.HasValue)
            {
                boot.Hud.SelectFacility("tavern");
                cam.Target = tavernAt.Value; cam.SetZoom01(0.2f);
                foreach (var amount in new[] { 0, 5 })
                {
                    boot.MapView.PreviewStock("drink", amount);
                    boot.MapView.UpdateStock(runner.World);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot("stock_tavern_" + amount);
                }
                boot.MapView.PreviewStock("drink", null);
                boot.Hud.SelectFacility(null);
            }
            // 도구 꺼내기·돌려놓기(20.3 1b단계): 걸이 앞에서 검을 꺼내는 주민 → 검을 들고 걷기 → 연습
            Talehold.Sim.Characters.Character holder = null;
            for (int k = 0; k < 2 * 24 * 60 && holder == null; k++)
            {
                runner.World.Tick();
                foreach (var c in runner.World.Characters.Present())
                    if (c.Action != null && !c.Action.Completed && c.Action.Errand != null && c.Action.ErrandUntil >= 0
                        && c.Action.Errand.Kind == Talehold.Sim.Fortress.ToolErrandKind.Fetch) { holder = c; break; }
            }
            if (holder != null)
            {
                var rack = holder.Action.Errand.Rack;
                cam.Target = World3D.World3dPlan.ToWorld(rack.X, rack.Y); cam.SetZoom01(0.12f);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("tool_fetch");
                for (int k = 0; k < 6 && holder.Tool == null; k++) runner.World.Tick();
                for (int k = 0; k < 4; k++) runner.World.Tick();
                cam.Target = World3D.World3dPlan.ToWorld(holder.Position.X, holder.Position.Y);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("tool_carry");
                for (int k = 0; k < 120 && !(holder.Action?.Performing ?? false); k++) runner.World.Tick();
                for (int k = 0; k < 3; k++) runner.World.Tick();
                cam.Target = World3D.World3dPlan.ToWorld(holder.Position.X, holder.Position.Y); cam.SetZoom01(0.16f);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("tool_train");
                cam.Target = World3D.World3dPlan.ToWorld(rack.X, rack.Y); cam.SetZoom01(0.12f);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("tool_rack_after");
            }
            Debug.Log("[Main3D] 도구 캡처: " + (holder == null ? "꺼내는 주민 없음" : holder.Name + " " + (holder.Tool?.Item ?? "맨손")));
            // 수확 더미와 나르기(20.4 2단계): 더미가 쌓이고 누군가 짐을 들 때까지 돌린 뒤 더미와 나르는 주민을 찍는다
            Talehold.Sim.Characters.Character carrier = null;
            // 농부가 없으면 한 명을 농부로 배치한다(성주의 직무 배치 명령, 13.4)
            if (!System.Linq.Enumerable.Any(runner.World.Characters.Present(), c => c.JobId == "farmer"))
            {
                var first = System.Linq.Enumerable.FirstOrDefault(runner.World.Characters.Present());
                if (first != null) runner.World.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(first.Id, "farmer"));
            }
            for (int k = 0; k < 4 * 24 * 60 && carrier == null; k++)
            {
                runner.World.Tick();
                foreach (var c in runner.World.Characters.Present())
                    if (c.Carrying != null && c.Move.Moving) { carrier = c; break; }
            }
            var pileAt = Talehold.Sim.Economy.HaulSystem.PileOf(runner.World, "farm");
            if (pileAt.HasValue)
            {
                cam.Target = World3D.World3dPlan.ToWorld(pileAt.Value.tile.X, pileAt.Value.tile.Y); cam.SetZoom01(0.14f);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("haul_pile");
            }
            if (carrier != null)
            {
                for (int k = 0; k < 8; k++) runner.World.Tick();
                cam.Target = World3D.World3dPlan.ToWorld(carrier.Position.X, carrier.Position.Y); cam.SetZoom01(0.12f);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("haul_carry");
            }
            // 밭 칸 모양과 도구를 든 농부 (21.5 묶음 2)
            if (runner.World.Farm != null)
            {
                Talehold.Sim.Characters.Character farmer = null;
                for (int k = 0; k < 24 * 60 && farmer == null; k++)
                {
                    runner.World.Tick();
                    foreach (var c in runner.World.Characters.Present())
                        if (c.Action != null && !c.Action.Completed && c.Action.Performing && c.Action.FarmTask.HasValue) { farmer = c; break; }
                }
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (var kv in runner.World.Farm.Plots)
                {
                    var t = runner.World.Farm.PlotTile(runner.World, kv.Key);
                    sum += World3D.World3dPlan.ToWorld(t.X, t.Y); n++;
                }
                if (n > 0)
                {
                    cam.Target = sum / n; cam.SetZoom01(0.2f);
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("farm_plots");
                }
                if (farmer != null)
                {
                    cam.Target = World3D.World3dPlan.ToWorld(farmer.Position.X, farmer.Position.Y); cam.SetZoom01(0.06f);
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("farm_work");
                }
                Debug.Log("[Main3D] 밭 캡처: 칸 " + n + " · " + (farmer == null ? "일하는 농부 없음" : farmer.Name + " " + farmer.Action.FarmTask.Value.Work));
            }
            Debug.Log("[Main3D] 나르기 캡처: 더미 " + runner.World.Haul?.Total("farm") + " · " + (carrier == null ? "나르는 주민 없음" : carrier.Name + " " + carrier.Carrying?.Total));
            // 마을 전경(낮): 시설 외관이 한눈에
            foreach (var (name, yaw, zoom) in new[] { ("build_village", 25f, 0.62f), ("build_village2", 205f, 0.62f) })
            {
                cam.Target = new Vector3(31.5f, 0, -31.5f); cam.Yaw = yaw; cam.SetZoom01(zoom);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot(name);
            }
            cam.Yaw = 25;
            // 시설 외관 하나씩(건물·장소 3단계)
            foreach (var f in runner.World.Map.Facilities.All)
            {
                if (f.Level <= 0) continue;
                var at = boot.FacilityCenter(f.Def.Id);
                if (!at.HasValue) continue;
                cam.Target = at.Value; cam.SetZoom01(0.36f); // interiorZoom보다 멀리: 닫힌 외관
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("fac_" + f.Def.Id);
                // 연 모습(15.2): 시설을 고르면 실내가 열린다
                boot.Hud.SelectFacility(f.Def.Id);
                cam.SetZoom01(0.26f);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("fac_" + f.Def.Id + "_open");
                boot.Hud.SelectFacility(null);
            }
            // 공사 표시(09 9.0.6 공사): 빈 부지 하나를 찍고, 짓기를 명령해 진행 중간·끝 무렵을 찍는다
            // 짓기 명령이 받아들여지는 첫 빈 부지(부지가 막혔거나 선행 시설이 필요하면 다음)
            Talehold.Sim.Fortress.FacilityLevels.Entry plot = null;
            var w0 = runner.World;
            foreach (var f in w0.Map.Facilities.All)
            {
                if (f.Level != 0 || f.Def.Level(1)?.Building == null || f.Def.Plot == null || f.Def.Plot.Length != 4) continue;
                var p0 = f.Def.Plot;
                cam.Target = World3D.World3dPlan.ToWorld(p0[0] + p0[2] / 2, p0[1] + p0[3] / 2); cam.SetZoom01(0.3f);
                boot.Refresh(true);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("build_plot_sign");
                w0.Enqueue(new Talehold.Sim.Fortress.OrderBuildCommand(f.Def.Id));
                w0.Tick();
                if (w0.Map.Facilities.Pending(f.Def.Id) != null) { plot = f; break; }
            }
            if (plot != null)
            {
                var p = plot.Def.Plot;
                cam.Target = World3D.World3dPlan.ToWorld(p[0] + p[2] / 2, p[1] + p[3] / 2); cam.SetZoom01(0.34f);
                foreach (var (name, until) in new[] { ("build_construction_mid", 0.5f), ("build_construction_late", 0.85f) })
                {
                    for (int k = 0; k < 3 * 24 * 60; k++)
                    {
                        runner.World.Tick();
                        var site = runner.World.Map.Facilities.Pending(plot.Def.Id);
                        if (site == null || site.RequiredMinutes <= 0 || site.WorkMinutes / site.RequiredMinutes >= until) break;
                    }
                    var s2 = runner.World.Map.Facilities.Pending(plot.Def.Id);
                    Debug.Log($"[Main3D] 공사 캡처 {name}: {plot.Def.Id} 진행 {(s2 == null ? "없음(거절 또는 완공)" : (s2.WorkMinutes / Mathf.Max(1, s2.RequiredMinutes)).ToString("P0"))}");
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot(name);
                }
            }
            runner.Paused = false;
            cam.Target = center; cam.SetZoom01(cam.DefaultZoom01);
            // 가까이: 걷고 있는 주민을 따라가며 두 장(걷기 동작 확인). 없으면 첫 주민.
            CharacterId? someone = null;
            for (float waited = 0; waited < 8f && !someone.HasValue; waited += 0.25f)
            {
                someone = boot.Residents.FirstMoving();
                if (!someone.HasValue) yield return new WaitForSecondsRealtime(0.25f);
            }
            if (!someone.HasValue) foreach (var id in boot.Residents.Ids) { someone = id; break; }
            if (someone.HasValue)
            {
                boot.Markers.Selected = someone;
                runner.SpeedIndex = 0;
                cam.SetZoom01(0.02f);
                for (int k = 0; k < 2; k++)
                {
                    var at = boot.Residents.PositionOf(someone.Value);
                    if (at.HasValue) cam.Target = at.Value;
                    yield return new WaitForSecondsRealtime(k == 0 ? 1f : 0.35f);
                    at = boot.Residents.PositionOf(someone.Value);
                    if (at.HasValue) { cam.Target = at.Value; cam.Apply(); }
                    yield return Shot(k == 0 ? "build_close" : "build_close2");
                }
                boot.Markers.Selected = null;
                runner.SpeedIndex = 2;
            }
            // -main3dClean: HUD 없이 같은 장면(UI 시안의 바탕, 07 7.3 설계용)
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-main3dClean") >= 0)
            {
                var canvas = boot.Hud.Canvas.gameObject;
                canvas.SetActive(false);
                runner.SpeedIndex = 0;
                cam.Target = center; cam.Yaw = 25; cam.SetZoom01(cam.DefaultZoom01);
                yield return new WaitForSecondsRealtime(1.2f);
                yield return Shot("clean_default");
                foreach (var id in boot.Residents.Ids)
                {
                    boot.Markers.Selected = id;
                    var at = boot.Residents.PositionOf(id);
                    if (!at.HasValue) continue;
                    cam.Target = at.Value; cam.SetZoom01(0.12f);
                    yield return new WaitForSecondsRealtime(1f);
                    at = boot.Residents.PositionOf(id);
                    if (at.HasValue) { cam.Target = at.Value; cam.Apply(); }
                    yield return Shot("clean_resident");
                    break;
                }
                boot.Markers.Selected = null;
                cam.Target = center + new Vector3(-6f, 0, 4f); cam.SetZoom01(0.25f);
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot("clean_mid");
                canvas.SetActive(true);
                runner.SpeedIndex = 2;
            }
            // 시설 고르기(07 7.3 Main3D 2층): 선술집이 있으면 선술집, 없으면 첫 시설
            {
                var facilities = runner.World.Map.Facilities.All;
                string pick = null;
                foreach (var f in facilities) if (f.Level > 0 && (pick == null || f.Def.Id == "tavern")) pick = f.Def.Id;
                if (pick != null)
                {
                    boot.Hud.SelectFacility(pick);
                    var at = boot.FacilityCenter(pick);
                    if (at.HasValue) { cam.Target = at.Value; cam.SetZoom01(0.25f); }
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("build_facility");
                    cam.SetZoom01(0.12f); // 가까이: 고른 건물이 열린 모습(15.2)
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot("build_interior");
                    boot.Hud.SelectFacility(null);
                    // 마우스 올림 강조: 같은 건물 위에 마우스가 있는 것처럼(07 7.3)
                    if (at.HasValue)
                    {
                        var sp = cam.ToScreen(at.Value);
                        boot.HoverOverride = new Vector2(sp.x, sp.y);
                        yield return new WaitForSecondsRealtime(0.5f);
                        yield return Shot("build_hover");
                        boot.HoverOverride = null;
                    }
                }
            }
            // 자원 고르기(07 7.3 Main3D 2층 자원): 시작점에서 가장 가까운 나무·바위
            {
                var map = runner.World.Map;
                Talehold.Data.Tile? best = null;
                int bestD = int.MaxValue;
                for (int y = 0; y < map.Grid.Height; y++)
                    for (int x = 0; x < map.Grid.Width; x++)
                    {
                        var t = new Talehold.Data.Tile(x, y);
                        if (map.ResourceAt(t) == null) continue;
                        int d = Mathf.Abs(x - start[0]) + Mathf.Abs(y - start[1]);
                        if (d < bestD) { bestD = d; best = t; }
                    }
                if (best.HasValue)
                {
                    boot.Hud.SelectScenery(best);
                    cam.Target = World3D.World3dPlan.ToWorld(best.Value.X, best.Value.Y); cam.SetZoom01(0.2f);
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("build_resource");
                    boot.Hud.SelectScenery(null);
                }
            }
            cam.Target = new Vector3(31.5f, 0, -31.5f); cam.SetZoom01(1f);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("build_far");
            // 저녁까지 틱을 직접 돌린다(같은 Sim, 빠르게)
            runner.Paused = true;
            var world = runner.World;
            int toNight = ((20 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toNight; k++) world.Tick();
            cam.Target = center; cam.SetZoom01(cam.DefaultZoom01);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("build_night");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        /// <summary>
        /// 빌드 확인 캡처 (`-main3dShotSmoke`, docs/process/testing.md 빌드): 새 판이 뜨고 그려지는지만 짧게 본다.
        /// 기본 화면(build_default) 뒤에 마을 전경, 주민 한 명 가까이(고르기만, 실제 클릭과 같은 길), 그 주민의 정보창,
        /// 건물 안의 주민을 고른 장면과 선택을 푼 장면(InsideShots), 밤을 찍는다.
        /// </summary>
        IEnumerator SmokeShots(Main3DBootstrap boot, Main3DCamera cam, Vector3 center)
        {
            var runner = boot.Runner;
            cam.Target = new Vector3(31.5f, 0, -31.5f); cam.SetZoom01(0.62f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("smoke_village");
            CharacterId? someone = boot.Residents.FirstMoving();
            if (!someone.HasValue) foreach (var id in boot.Residents.Ids) { someone = id; break; }
            if (someone.HasValue)
            {
                boot.SelectForShot(someone); // 실제 클릭과 같은 길: 고르기만 하고 열림은 규칙(15.2)이 정한다
                cam.SetZoom01(0.08f);
                var at = boot.Residents.PositionOf(someone.Value);
                if (at.HasValue) cam.Target = at.Value;
                yield return new WaitForSecondsRealtime(1.2f);
                at = boot.Residents.PositionOf(someone.Value);
                if (at.HasValue) { cam.Target = at.Value; cam.Apply(); }
                yield return Shot("smoke_resident");
                LogResident(boot, someone.Value, "smoke_resident"); // 찍은 뒤: 그 프레임의 LateUpdate가 연 상태를 본다
                boot.Info.Show(someone.Value, Talehold.View.Info.InfoPanel.Tab.Overview);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("smoke_info");
                boot.Info.Close();
                boot.SelectForShot(null);
            }
            yield return InsideShots(boot, cam);
            // 저녁까지 틱을 직접 돌린다(같은 Sim, 빠르게)
            runner.Paused = true;
            int toNight = ((20 * 60) - runner.World.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toNight; k++) runner.World.Tick();
            runner.Paused = false;
            cam.Target = center; cam.SetZoom01(cam.DefaultZoom01);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("smoke_night");
            yield return new WaitForSecondsRealtime(0.5f);
        }

        /// <summary>
        /// 고른 주민이 건물 안 (15.2 3D 보기 규칙, 2026-12-05): 멈춘 채 틱을 돌려 실내에 든 주민이 생기면 실제 클릭과 같은 길로 고르고,
        /// 가운데 칸 규칙이 닿지 않는 확대(interiorZoom보다 멀리)에서 찍는다. 그다음 선택을 풀고 한 장 더 찍는다(바로 닫힌다).
        /// </summary>
        IEnumerator InsideShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            runner.Paused = true;
            CharacterId? inside = null;
            for (int k = 0; k < 6 * 60 && !inside.HasValue; k++)
            {
                world.Tick();
                foreach (var c in world.Characters.Present())
                {
                    var place = boot.PlaceAndOpenOf(c.Id).place; // 지붕이 있는 건물(실내가 있는 곳)만
                    if (place != null && System.Linq.Enumerable.Contains(boot.MapView.InteriorPlaces, place)) { inside = c.Id; break; }
                }
            }
            if (!inside.HasValue) { Debug.Log("[SmokeShot] 실내에 든 주민을 찾지 못했다"); runner.Paused = false; yield break; }
            for (int k = 0; k < 3; k++) yield return null; // 보간이 직전 위치에 남지 않게
            boot.SelectForShot(inside);
            cam.SetZoom01(0.45f);
            var at = boot.Residents.PositionOf(inside.Value);
            if (at.HasValue) cam.Target = at.Value;
            yield return new WaitForSecondsRealtime(1.2f);
            at = boot.Residents.PositionOf(inside.Value);
            if (at.HasValue) { cam.Target = at.Value; cam.Apply(); }
            yield return Shot("smoke_resident_inside");
            LogResident(boot, inside.Value, "smoke_resident_inside");
            boot.SelectForShot(null);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("smoke_resident_deselect");
            LogResident(boot, inside.Value, "smoke_resident_deselect");
            runner.Paused = false;
        }

        static void LogResident(Main3DBootstrap boot, CharacterId id, string shot)
        {
            var c = boot.Runner.World.Characters.Get(id);
            var (place, open) = boot.PlaceAndOpenOf(id);
            var center = World3D.World3dPlan.ToTile(boot.CameraRig.Target);
            var seen = boot.Residents.PositionOf(id);
            var seenTile = seen.HasValue ? World3D.World3dPlan.ToTile(seen.Value) : center;
            Debug.Log($"[SmokeShot] {shot}: {c?.Name} 칸 {c?.Position.X},{c?.Position.Y} 행동 {c?.Action?.Def?.Id} 건물 {place ?? "없음"} 열림 {open} 확대 {boot.CameraRig.Zoom01:F2}"
                + $" · 보이는 위치 칸 {seenTile.X},{seenTile.Y} · 화면 가운데 칸 {center.X},{center.Y} 건물 {boot.MapView.PlaceAt(center) ?? "없음"}");
        }

            /// <summary>
        /// 공사 자재 나르기 캡처 (20.4 3단계, `-main3dShotMaterial`): 시작 창고 자재로 대장간 강화를 주문하고 인부 둘을 둔 뒤,
        /// 판재를 든 주민·현장 자재 더미(반·가득)를 찍는다. 다른 캡처 장면을 바꾸지 않게 따로 돈다.
        /// </summary>
        IEnumerator MaterialShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            // 공사 자재 나르기 (20.4 3단계): 대장간 강화를 주문하고 인부 둘을 둔 뒤, 낮에 판재를 든 주민과 현장 자재 더미
            var world = runner.World;
            runner.Paused = true;
            var smithy = world.Map.Facilities.Find("smithy");
            if (smithy != null && world.Map.Facilities.Queue.Count == 0)
            {
                foreach (var c in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(world.Characters.Present(), x => x.Id.Value), 2))
                    world.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(c.Id, "laborer"));
                world.Enqueue(new Talehold.Sim.Fortress.OrderUpgradeCommand("smithy"));
                world.Tick();
                Debug.Log("[Main3D] 자재 캡처 주문: " + (System.Linq.Enumerable.LastOrDefault(world.Commands.History).Result.ErrorKey ?? "수락")
                    + " · 단계 " + world.Run.Phase + " · 창고 자재 " + world.Economy.Stockpile.Material);
                Talehold.Sim.Characters.Character porter = null;
                for (int k = 0; k < 24 * 60 && porter == null; k++)
                {
                    world.Tick();
                    foreach (var c in world.Characters.Present())
                        if (c.Carrying?.Item == Talehold.Data.ItemIds.Material && c.Move.Moving) { porter = c; break; }
                }
                if (porter != null)
                {
                    for (int k = 0; k < 20 && porter.Carrying != null; k++) world.Tick(); // 창고를 나와 현장으로 걷는 길
                    cam.Target = World3D.World3dPlan.ToWorld(porter.Position.X, porter.Position.Y); cam.SetZoom01(0.08f); cam.Yaw = 115;
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("haul_material");
                    Debug.Log("[Main3D] 자재 짐 캡처 때: " + porter.Name + " 짐 " + (porter.Carrying?.Item ?? "없음") + " " + porter.Carrying?.Total + " · 칸 " + porter.Position);
                }
                var site = world.Map.Facilities.Queue.Count > 0 ? world.Map.Facilities.Queue[0] : null;
                var drop = Talehold.Sim.Economy.HaulSystem.SiteDropOf(world);
                for (int k = 0; k < 24 * 60 && site != null && site.MaterialDelivered < site.MaterialNeeded / 2; k++) world.Tick();
                if (drop.HasValue)
                {
                    cam.Target = World3D.World3dPlan.ToWorld(drop.Value.tile.X, drop.Value.tile.Y); cam.SetZoom01(0.16f);
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("site_material_half");
                }
                for (int k = 0; k < 2 * 24 * 60 && site != null && site.MaterialDelivered < site.MaterialNeeded && System.Linq.Enumerable.Contains(world.Map.Facilities.Queue, site); k++) world.Tick();
                if (drop.HasValue && System.Linq.Enumerable.Contains(world.Map.Facilities.Queue, site))
                {
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return Shot("site_material_full");
                }
                Debug.Log("[Main3D] 자재 캡처: " + (porter == null ? "나르는 주민 없음" : porter.Name) + " · 받은 자재 " + site?.MaterialDelivered + "/" + site?.MaterialNeeded);
            }
        }
            /// <summary>
        /// "왜?" 캡처 (07 7.8 뿌리 사실·남긴 것, `-main3dShotWhy`): 시작 사연을 펼친 인생 기록, 고민 한 줄 [왜?]가 여는 개요 탭,
        /// 막힌 강화의 이유가 보이는 시설 카드(대장간 강화로 자재를 쓴 뒤의 의무실).
        /// </summary>
        /// <summary>
        /// 손 도구 근접 캡처 (09-resident-motion-3d 이동과 농사, `-main3dShotHeld`): 넷을 농부로 두고 틱을 돌리다
        /// 밭 작업 도구(dig·sow·water·harvest)를 든 주민을 처음 보면 가까이 두 방향에서 몇 장 찍는다.
        /// </summary>
        IEnumerator HeldShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            runner.Paused = true;
            var people = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderBy(
                System.Linq.Enumerable.Where(world.Characters.Present(), c => c.Status == Talehold.Sim.Characters.CharacterStatus.Active), c => c.Id.Value), 4));
            foreach (var c in people) world.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(c.Id, "farmer"));
            var want = new System.Collections.Generic.List<string> { "dig", "sow", "water", "harvest" };
            for (int k = 0; k < 6 * 24 * 60 && want.Count > 0; k++)
            {
                world.Tick();
                if (k % 5 != 0) continue;
                yield return null;
                foreach (var c in people)
                {
                    string held = boot.Residents.HeldOf(c.Id);
                    if (held == null || !want.Contains(held)) continue;
                    var at = boot.Residents.PositionOf(c.Id);
                    if (!at.HasValue) continue;
                    want.Remove(held);
                    cam.Target = at.Value + Vector3.up * 0.8f; cam.SetZoom01(0f);
                    for (int yaw = 0; yaw < 2; yaw++)
                    {
                        cam.Yaw = 25 + yaw * 140;
                        for (int f = 0; f < 3; f++)
                        {
                            yield return new WaitForSecondsRealtime(0.45f);
                            Debug.Log($"[HeldShot] {held} {yaw}{f}: " + boot.Residents.HeldDebug(c.Id));
                            yield return Shot($"held_{held}_{yaw}{f}");
                        }
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// 훈련장 검 연습 캡처 (09-resident-motion-3d L2_Train, `-main3dShotTrain`): 틱을 돌리다 SwordCombo를 재생하는 주민을
        /// 처음 보면 가까이 여덟 장(0.3초 간격) 찍는다.
        /// </summary>
        /// <summary>
        /// 장터 1 캡처 (13.6 장터 단계 15, `-main3dShotMarket`): 좌판 주인이 자기 노점 상인 자리에 선 저녁과,
        /// 요리사·날식량 손님이 노점 손님 자리에 선 모습을 찾아 찍는다(멈춘 채 틱을 직접 돌린다).
        /// </summary>
        IEnumerator MarketShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            runner.Paused = true;
            // 낮 장터(단계 16): 가격판 글자판과 좌판 물건 단계 미리보기(0·12·40)
            Vector3 sum = Vector3.zero; int n = 0; // 시장 가구 가운데(마당 시설이라 건물 영역이 없다)
            foreach (var f in world.Map.Def.Furniture)
                if (f.Place == "market" && f.Pos != null && f.Pos.Length >= 2) { sum += World3D.World3dPlan.ToWorld(f.Pos[0], f.Pos[1]); n++; }
            if (n > 0)
            {
                cam.Target = sum / n; cam.Yaw = 25; cam.SetZoom01(0.22f);
                yield return new WaitForSecondsRealtime(1f);
                yield return Shot("market_day");
                foreach (var amount in new[] { 0, 12, 40 })
                {
                    boot.MapView.PreviewStalls(amount);
                    boot.MapView.UpdateStalls(world);
                    cam.SetZoom01(0.1f);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot("stall_goods_" + amount);
                    foreach (var f in world.Map.Def.Furniture) // 첫 노점을 가까이
                        if (f.Type == "stall" && f.Pos != null) { cam.Target = World3D.World3dPlan.ToWorld(f.Pos[0], f.Pos[1]) + Vector3.up * 0.8f; break; }
                    cam.Yaw = 60; cam.SetZoom01(0f);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot("stall_goods_front_" + amount);
                    cam.Yaw = 25; cam.Target = sum / n;
                }
                boot.MapView.PreviewStalls(null);
            }
            bool vend = false, shop = false;
            for (int k = 0; k < 4 * 24 * 60 && !(vend && shop); k++)
            {
                world.Tick();
                if (k % 5 != 0) continue;
                yield return null;
                foreach (var c in world.Characters.Present())
                {
                    bool v = !vend && c.Activity == Sim.Characters.Activity.Vending;
                    bool s = !shop && c.Activity == Sim.Characters.Activity.Shopping;
                    if (!v && !s) continue;
                    var at = boot.Residents.PositionOf(c.Id);
                    if (!at.HasValue) continue;
                    for (int f = 0; f < 4; f++) yield return null; // 자리에 붙은 자세가 그려지게
                    string name = v ? "stall_vend" : "stall_shop";
                    Debug.Log($"[MarketShot] {world.Clock.Day}일 {world.Clock.Hour}:{world.Clock.Minute:00} {c.Name} {c.JobId} {c.Activity} 행동 {c.Action?.Def.Id}");
                    cam.Target = at.Value + Vector3.up * 0.6f; cam.Yaw = 25; cam.SetZoom01(0.08f);
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot(name + "_close");
                    cam.Yaw = 205; // 반대쪽(노점 뒤 상인 자리가 차양에 가리지 않게)
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot(name + "_back");
                    cam.Yaw = 25;
                    cam.SetZoom01(0.3f);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot(name + "_wide");
                    if (v) vend = true; else shop = true;
                    break;
                }
            }
            if (!vend) Debug.Log("[MarketShot] 좌판에 선 주인을 찾지 못했다");
            if (!shop) Debug.Log("[MarketShot] 노점 손님을 찾지 못했다");
        }

        IEnumerator TrainShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            runner.Paused = true;
            for (int k = 0; k < 3 * 24 * 60; k++)
            {
                world.Tick();
                if (k % 5 != 0) continue;
                yield return null;
                bool late = k > 24 * 60; // 하루가 지나도 칼 든 사람이 없으면 빈손이라도 찍는다
                if (k % 600 == 0)
                    foreach (var c in world.Characters.Present())
                        if (boot.Residents.ClipOf(c.Id) == "SwordDrill")
                            Debug.Log($"[TrainShot] {world.Clock.Day}일 {world.Clock.Hour}시 {c.Name} 직무 {c.JobId} 도구 {c.Tool?.Item ?? "없음"} 손 {boot.Residents.HeldOf(c.Id) ?? "없음"}");
                foreach (var c in world.Characters.Present())
                {
                    if (boot.Residents.ClipOf(c.Id) != "SwordDrill") continue;
                    if (boot.Residents.HeldOf(c.Id) != "sword" && !late) continue;
                    var at = boot.Residents.PositionOf(c.Id);
                    if (!at.HasValue) continue;
                    cam.Target = at.Value + Vector3.up * 0.8f; cam.SetZoom01(0f); cam.Yaw = 25;
                    Debug.Log($"[TrainShot] {c.Name} 손 {boot.Residents.HeldOf(c.Id)}");
                    for (int f = 0; f < 8; f++)
                    {
                        yield return new WaitForSecondsRealtime(0.3f);
                        yield return Shot($"train_{f}");
                    }
                    yield break;
                }
            }
            Debug.Log("[TrainShot] 검 연습하는 주민을 찾지 못했다");
        }

        /// <summary>
        /// 잠자기 캡처 (09-resident-motion-3d L4_Sleep, `-main3dShotSleep`): 새벽 1시까지 돌리고 실내를 모두 연 뒤,
        /// Sleep 계열 동작을 재생하는 주민을 가까이 두 방향에서 찍는다(최대 넷).
        /// </summary>
        IEnumerator SleepShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            runner.Paused = true;
            int toNight = ((25 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toNight; k++) world.Tick();
            for (int k = 0; k < 3; k++) { world.Tick(); yield return null; } // 보간이 직전 위치에서 걷기로 남지 않게 한 틱씩
            foreach (var p in boot.MapView.InteriorPlaces) boot.MapView.SetOpen(p, true);
            yield return new WaitForSecondsRealtime(1f);
            int n = 0;
            foreach (var c in world.Characters.Present())
            {
                string clip = boot.Residents.ClipOf(c.Id);
                if (clip == null || !clip.StartsWith("Sleep")) continue;
                var at = boot.Residents.PositionOf(c.Id);
                if (!at.HasValue) continue;
                Debug.Log($"[SleepShot] {c.Name} 클립 {clip} 위치 {at.Value} 엉덩이 높이 {boot.Residents.HipsY(c.Id):F2}");
                cam.Target = at.Value; cam.SetZoom01(0f);
                for (int yaw = 0; yaw < 2; yaw++)
                {
                    cam.Yaw = 25 + yaw * 90;
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot($"sleep_{n}_{yaw}");
                }
                if (++n >= 4) break;
            }
            if (n == 0)
                foreach (var c in world.Characters.Present())
                    Debug.Log($"[SleepShot] 못 찾음: {world.Clock.Day}일 {world.Clock.Hour}시 {c.Name} 클립 {boot.Residents.ClipOf(c.Id)} 행동 {c.Action?.Def?.Id}");
        }

        /// <summary>
        /// 성주의 하루 띠와 식탁 손님 고르기 (`-main3dShotLord`, 07 7.17): 띠 → 고르기판(셋, 앙숙 쌍이 있으면 그 쌍부터) →
        /// 하나만 고른 판(막힌 [차린다]) → 차린 뒤 잡힌 띠 → 18시 차려진 식탁(장소로 가서 첫 손님을 고른다) → 손님 정보창 → 밤의 고르기판(자는 사람).
        /// </summary>
        IEnumerator LordShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var runner = boot.Runner;
            var world = runner.World;
            var lord = boot.LordPanel;
            var def = Lord.LordReader.Def(world, runner.Data);
            runner.Paused = true;
            var home = cam.Target;
            float homeZoom = cam.Zoom01;
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("lord_strip");
            if (def == null || lord == null) { Debug.Log("[lord-shot] 자리 종류가 없어 띠만 찍었다"); yield break; }

            // 손님 셋: 앙숙 쌍이 있으면 그 쌍부터, 나머지는 ID 순
            lord.OpenPicker();
            var free = new System.Collections.Generic.List<CharacterId>();
            foreach (var c in lord.Picker.Candidates) if (c.Available) free.Add(c.Id);
            var picks = new System.Collections.Generic.List<CharacterId>();
            for (int i = 0; i < free.Count && picks.Count == 0; i++)
                for (int j = i + 1; j < free.Count; j++)
                    if (Talehold.Sim.Lord.Occasions.HostilePair(world, free[i], free[j])) { picks.Add(free[i]); picks.Add(free[j]); break; }
            bool hostile = picks.Count > 0;
            foreach (var id in free) { if (picks.Count >= 3) break; if (!picks.Contains(id)) picks.Add(id); }
            foreach (var id in picks) lord.PickForShot(id);
            Debug.Log($"[lord-shot] 고른 손님 {string.Join(",", picks)} · 앙숙 쌍 {(hostile ? "있음" : "없음")} · 고를 수 있는 사람 {free.Count}");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_picker");

            // 하나만 고른 판: [차린다]가 막히고 곁에 까닭이 보인다
            lord.ClosePicker();
            lord.OpenPicker();
            if (picks.Count > 0) lord.PickForShot(picks[0]);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_picker_reject");

            // 셋을 다시 골라 차린다: 판이 닫히고, 틱 하나 뒤 띠의 자리가 "잡힘"이 된다
            lord.ClosePicker();
            lord.OpenPicker();
            foreach (var id in picks) lord.PickForShot(id);
            lord.SubmitForShot();
            world.Tick();
            lord.Refresh();
            var last = world.Commands.History.Count > 0 ? world.Commands.History[world.Commands.History.Count - 1] : default;
            Debug.Log($"[lord-shot] 차림 결과 {(last.Command == null ? "-" : last.Result.Accepted ? "받음" : last.Result.ErrorKey)}");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_strip_booked");

            // 18시: 모이고 차려진다. 띠의 자리를 누른 것과 같은 길로 장소에 가서 첫 손님을 고른다(지붕은 15.2 규칙이 연다)
            Talehold.Sim.Lord.OccasionRecord rec = null;
            foreach (var r in world.Occasions.All) if (r.Kind == def.Id) rec = r;
            if (rec != null)
            {
                for (int k = 0; k < 24 * 60 && rec.Status != Talehold.Sim.Lord.OccasionStatus.Held
                                 && rec.Status != Talehold.Sim.Lord.OccasionStatus.Done && rec.Status != Talehold.Sim.Lord.OccasionStatus.Cancelled; k++) world.Tick();
                // 다음 식탁의 대화 직전까지만 멈춘 채로 돌린다. 대화 틱은 흘리는 동안 오게 해서 말풍선이 떠 있을 때 찍는다
                long talkAt = rec.HeldTick;
                if (def.Gather.TalkEveryMinutes > 0)
                    while (talkAt <= world.Clock.Tick + 2) talkAt += def.Gather.TalkEveryMinutes;
                while (world.Clock.Tick < talkAt - 2 && rec.Status == Talehold.Sim.Lord.OccasionStatus.Held) world.Tick();
                Debug.Log($"[lord-shot] 자리 상태 {rec.Status} · {world.Clock.Day}일 {world.Clock.Hour:00}:{world.Clock.Minute:00} · 명단 {string.Join(",", rec.Participants)} · 다음 대화 틱 {talkAt}");
                var guest = Lord.LordReader.FirstGuest(rec);
                lord.OnFocus?.Invoke(rec.Place, guest);
                cam.SetZoom01(0.12f);
                yield return new WaitForSecondsRealtime(1.5f); // 카메라가 자리 잡게 멈춘 채로 기다린다
                runner.SpeedIndex = 0;
                runner.Paused = false; // 대화 틱이 오고 말풍선이 뜨게 흘린다
                float until = Time.realtimeSinceStartup + 10f;
                while (world.Clock.Tick < talkAt && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                runner.Paused = true;
                Debug.Log($"[lord-shot] 찍은 틱 {world.Clock.Tick} (대화 틱 {talkAt}) · 자리 상태 {rec.Status}");
                yield return new WaitForSecondsRealtime(0.3f);
                yield return Shot("lord_dinner_seated");
                if (guest.HasValue)
                {
                    boot.Info.Show(guest.Value, Talehold.View.Info.InfoPanel.Tab.Overview);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot("lord_dinner_info");
                    boot.Info.Close();
                }
            }

            // 밤: 자는 사람은 흐리게, 직무 자리에 까닭
            int toNight = ((23 * 60 + 30) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toNight; k++) world.Tick();
            boot.SelectForShot(null);
            cam.Target = home; cam.SetZoom01(homeZoom);
            lord.OpenPicker();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("lord_picker_unavailable");
            lord.ClosePicker();

            yield return AudienceShots(boot, cam, home, homeZoom);
        }

        /// <summary>
        /// 부름 (`-main3dShotLord`, 07 7.17 부름 판): 다음 날 9시(일 칸)에 ① 인용 후보가 없는 주민의 부름 판(듣기 열림, 상·꾸짖음 잠김과 까닭)
        /// ② 인용 후보가 있는 주민의 판(있을 때만. 사실을 만들어 넣지 않는다) ③ 듣기로 부른 뒤의 띠 ④ 성으로 걷는 주민의 카드
        /// ⑤ 성에 닿아 선 주민(가까이) ⑥ 근심 문장이 뜬 피드 ⑦ 그 주민의 정보창.
        /// </summary>
        IEnumerator AudienceShots(Main3DBootstrap boot, Main3DCamera cam, Vector3 home, float homeZoom)
        {
            var runner = boot.Runner;
            var world = runner.World;
            var lord = boot.LordPanel;
            var def = Lord.AudiencePanelModel.SummonDef(world, runner.Data);
            if (def == null || lord == null) { Debug.Log("[aud-shot] 부름 종류가 없어 찍지 않았다"); yield break; }
            runner.Paused = true;
            int toMorning = ((9 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toMorning; k++) world.Tick();
            lord.Refresh();
            cam.Target = home; cam.SetZoom01(homeZoom);

            // 부를 수 있는 주민 가운데 인용 후보가 없는 사람과 있는 사람 (ID 순). 후보 없는 사람은 성 안에 있는 사람이 먼저다(성 밖에서 오는 길은 길다).
            CharacterId? plain = null, plainOutside = null, cited = null;
            string citedOption = null;
            foreach (var c in world.Characters.Present())
            {
                if (!Lord.AudiencePanelModel.Button(world, runner.Data, c.Id).Enabled) continue;
                string with = null;
                foreach (var o in def.Options)
                    if (o.NeedsCite && Talehold.Sim.Lord.Occasions.CiteCandidates(world, def, o, c.Id).Count > 0) { with = o.Id; break; }
                if (with == null)
                {
                    bool outside = world.Outdoor?.WorkOf(c.Id) != null;
                    if (outside) { if (plainOutside == null) plainOutside = c.Id; }
                    else if (plain == null) plain = c.Id;
                }
                else if (cited == null) { cited = c.Id; citedOption = with; }
            }
            Debug.Log($"[aud-shot] {world.Clock.Day}일 {world.Clock.Hour:00}:{world.Clock.Minute:00} · 후보 없는 주민 {plain?.Value.ToString() ?? "-"} · 후보 있는 주민 {cited?.Value.ToString() ?? "-"} ({citedOption ?? "-"}) · 짬 {world.Lord.Attention}");
            plain = plain ?? plainOutside;
            var who = plain ?? cited;
            if (!who.HasValue) { Debug.Log("[aud-shot] 부를 수 있는 주민이 없다"); yield break; }

            // ① 부름 판: 카드의 [부르기]와 같은 길
            boot.SelectForShot(who);
            yield return new WaitForSecondsRealtime(0.5f);
            lord.OpenAudience(who.Value);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_audience_panel");

            // ② 인용 후보가 있는 주민의 판
            if (cited.HasValue)
            {
                lord.CloseAudience();
                boot.SelectForShot(cited);
                lord.OpenAudience(cited.Value);
                lord.SelectOptionForShot(citedOption);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("lord_audience_cite");
                Debug.Log($"[aud-shot] 인용 후보 {lord.Audience.Cites.Count}줄 · 고른 사실 {lord.Audience.Cite}");
                lord.CloseAudience();
                boot.SelectForShot(who);
                lord.OpenAudience(who.Value);
            }
            else Debug.Log("[aud-shot] 인용 후보가 있는 주민이 없어 후보 있는 판은 찍지 않았다");

            // ③ 듣기로 부른다: 판이 닫히고, 틱 하나 뒤 띠에 부름이 보인다
            string option = lord.Audience.Option;
            lord.SubmitAudienceForShot();
            world.Tick();
            lord.Refresh();
            var last = world.Commands.History.Count > 0 ? world.Commands.History[world.Commands.History.Count - 1] : default;
            Debug.Log($"[aud-shot] 부름 결과 {(last.Command == null ? "-" : last.Result.Accepted ? "받음" : last.Result.ErrorKey)} · 갈래 {option}");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_audience_strip");

            Talehold.Sim.Lord.OccasionRecord rec = null;
            foreach (var r in world.Occasions.All) if (r.Kind == def.Id) rec = r;
            if (rec == null) yield break;

            // ④ 성으로 걷는 동안의 카드: "지금 하는 일"과 이유 한 줄
            for (int k = 0; k < 15 && rec.Status != Talehold.Sim.Lord.OccasionStatus.Held; k++) world.Tick();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_audience_walk");

            // ⑤ 성에 닿아 섰다: 띠의 줄을 누른 것과 같은 길로 장소에 가서 가까이
            for (int k = 0; k < 300 && rec.Status != Talehold.Sim.Lord.OccasionStatus.Held && rec.Status != Talehold.Sim.Lord.OccasionStatus.Cancelled; k++) world.Tick();
            var standAt = Talehold.Sim.Lord.Occasions.StandFor(world, who.Value);
            Debug.Log($"[aud-shot] 자리 상태 {rec.Status} · {world.Clock.Hour:00}:{world.Clock.Minute:00} · 서는 칸 {standAt?.ToString() ?? "-"} · 주민 칸 {world.Characters.Get(who.Value)?.Position}");
            if (rec.Status == Talehold.Sim.Lord.OccasionStatus.Cancelled)
            {
                var gone = world.Characters.Get(who.Value);
                Debug.Log($"[aud-shot] 접혔다 · 남은 참석자 {rec.Participants.Count} · 주민의 지금 행동 {gone?.Action?.Def.Id ?? "-"} · 묶임 {gone?.BusyUntilTick} · 틱 {world.Clock.Tick}");
            }
            lord.OnFocus?.Invoke(rec.Place, who);
            if (standAt.HasValue) cam.Target = World3D.World3dPlan.ToWorld(standAt.Value.X, standAt.Value.Y);
            cam.SetZoom01(0.12f);
            yield return new WaitForSecondsRealtime(1.5f);
            var (place, open) = boot.PlaceAndOpenOf(who.Value);
            Debug.Log($"[aud-shot] 선 주민의 건물 {place ?? "-"} · 열림 {open}");
            yield return Shot("lord_audience_stand");

            // ⑥ 바탕 효과(근심)가 적용된 뒤의 피드, ⑦ 정보창
            for (int k = 0; k < 10 && !rec.BaseApplied; k++) world.Tick();
            int concerns = 0;
            foreach (var e in world.Log.Volatile) if (e.SubType == Talehold.Sim.Lord.Occasions.ConcernKind) concerns++;
            foreach (var e in world.Log.Permanent) if (e.SubType == Talehold.Sim.Lord.Occasions.ConcernKind) concerns++;
            Debug.Log($"[aud-shot] 바탕 효과 {(rec.BaseApplied ? "적용" : "아직")} · 근심 사실 {concerns}");
            cam.Target = home; cam.SetZoom01(homeZoom);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("lord_audience_concern_feed");
            boot.Info.Show(who.Value, Talehold.View.Info.InfoPanel.Tab.Overview);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("lord_audience_concern_info");
            boot.Info.Close();
        }

        IEnumerator WhyShots(Main3DBootstrap boot, Main3DCamera cam)
        {
            var world = boot.Runner.World;
            yield return Shot("guide_note"); // 부관 쪽지·식량 쪽지 (07 7.13, 7.3)
            var fact = System.Linq.Enumerable.FirstOrDefault(world.Log.Permanent, e => e.SubType == "Backstory");
            if (fact != null)
            {
                boot.Info.ShowFact(fact.Actors[0], fact.Id.Value);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("why_backstory");
                boot.Info.Current = Talehold.View.Info.InfoPanel.Tab.Relations;
                boot.Info.Close();
                boot.Info.Show(fact.Actors[0], Talehold.View.Info.InfoPanel.Tab.Overview);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("why_overview");
                boot.Info.Close();
            }
            world.Enqueue(new Talehold.Sim.Fortress.OrderUpgradeCommand("smithy")); // 자재를 써서 의무실 강화가 막히게 한다
            world.Tick();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("order_focus"); // 공사 주문 뒤 부지로 (07 7.3)
            boot.Hud.SelectFacility("infirmary");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("why_blocked_upgrade");
            boot.Hud.SelectFacility(null);
            // 자재 쪽지 (07 7.3): 채집꾼을 모두 농부로
            foreach (var c in System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(world.Characters.Present(), c => c.JobId == "gatherer")))
                world.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(c.Id, "farmer"));
            world.Tick();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("material_slip");
            // 효과 없는 단계의 쓰임 (07 시설 카드 효과 줄)
            boot.Hud.SelectFacility("training_ground");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("fac_furniture");
            boot.Hud.SelectFacility(null);
            // 창이 붙드는 멈춤 (07): 직무 보드를 연 채 4배속을 고른다
            boot.JobsBoard.Toggle();
            boot.Runner.SpeedIndex = 2; boot.Runner.Paused = false;
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("held_pause");
            boot.JobsBoard.Toggle();
            boot.Runner.Paused = true;
            // 완공 알림 (07): 대장간 공사가 끝날 때까지 돌린다
            for (int k = 0; k < 4 * 24 * 60 && world.Map.Facilities.Queue.Count > 0; k++) world.Tick();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("built_notice");
            // 따라가기 쪽지 (07 7.3 카메라)
            var someone = System.Linq.Enumerable.First(world.Characters.Present());
            boot.FollowForShot(someone.Id);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("follow_slip");
            boot.FollowForShot(null);
            // 멀리·밤 (09 9.0.2 거리·밤)
            cam.Target = new Vector3(31.5f, 0, -31.5f); cam.SetZoom01(1f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("cam_far");
            int toNight = ((21 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toNight; k++) world.Tick();
            cam.SetZoom01(cam.DefaultZoom01);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("cam_night");
            // 밭 울타리 (15 울타리): 다음 날 10시, 농부가 밭에 있을 때 가까이
            int toMorning = ((10 * 60) - world.Clock.MinuteOfDay + 24 * 60) % (24 * 60);
            for (int k = 0; k < toMorning; k++) world.Tick();
            cam.Target = new Vector3(13.5f, 0, -12.5f); cam.SetZoom01(0.25f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("farm_fence");
            cam.SetZoom01(0f);
            cam.Target = new Vector3(8f, 0, -12.5f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("farm_fence_near");
            // 이유 문장 (12.10, 07 7.8): 양보절이나 덧붙임이 붙은 주민을 먼저 고른다. 문장 + 접힌 [자세히], 펼친 [자세히]
            Talehold.Sim.Core.CharacterId? pick = null;
            int best = -1;
            foreach (var c in System.Linq.Enumerable.OrderBy(world.Characters.Present(), x => x.Id.Value))
            {
                var why = Talehold.View.Info.ResidentInfo.Build(world, boot.Runner.Data, c.Id)?.Why;
                if (why == null || why.Kind == Talehold.View.Info.WhyKind.None || why.Kind == Talehold.View.Info.WhyKind.Battle) continue;
                int rank = why.Kind == Talehold.View.Info.WhyKind.Unknown ? 0 : 1 + (why.Also != null ? 1 : 0) + (why.Used.Count > 1 ? 1 : 0);
                if (rank > best) { best = rank; pick = c.Id; }
            }
            if (pick.HasValue)
            {
                boot.Info.Show(pick.Value, Talehold.View.Info.InfoPanel.Tab.Overview);
                boot.Info.RevealWhy(false);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("why_sentence");
                boot.Info.RevealWhy(true);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("why_sentence_detail");
                Debug.Log("[Main3D] 이유 문장 캡처: " + world.Characters.Get(pick.Value).Name + " · " + boot.Info.Info?.Why?.Text);
                boot.Info.Close();
            }
            yield return WhyCardShots(boot);
        }

        /// <summary>자동 캡처용: 지금 상태로 그 주민의 카드 이유 한 줄(첫 문장)을 만든다. 없으면 null.</summary>
        static Talehold.View.Info.WhyResult WhyOf(Main3DBootstrap boot, Talehold.Sim.Characters.Character c)
        {
            var data = boot.Runner.Data;
            if (c.Injury == Talehold.Sim.Characters.InjuryLevel.Dying) return null;
            return Talehold.View.Info.WhySentence.Build(Talehold.View.Info.WhySentence.ContextOf(boot.Runner.World, data, c), data.Strings, Talehold.View.Info.WhyNumbers.From(data));
        }

        /// <summary>
        /// 이유 2차 캡처 (07 7.3 카드 이유 한 줄, 12.10 상황 문장): 카드의 짧은 한 줄·두 줄로 감기는 긴 한 줄,
        /// 말을 받는 중인 주민의 정보창과 카드. 장면이 없으면 그 그림은 건너뛰고 로그만 남긴다.
        /// </summary>
        IEnumerator WhyCardShots(Main3DBootstrap boot)
        {
            var world = boot.Runner.World;
            Talehold.Sim.Core.CharacterId? shortest = null, longest = null;
            int shortLen = int.MaxValue, longLen = -1;
            foreach (var c in System.Linq.Enumerable.OrderBy(world.Characters.Present(), x => x.Id.Value))
            {
                string line = Talehold.View.Ui.ResidentCard.WhyLine(WhyOf(boot, c));
                if (line == null) continue;
                if (line.Length < shortLen) { shortLen = line.Length; shortest = c.Id; }
                if (line.Length > longLen) { longLen = line.Length; longest = c.Id; }
            }
            foreach (var (id, name) in new[] { (shortest, "why_card_short"), (longest, "why_card_long") })
            {
                if (!id.HasValue) continue;
                boot.SelectForShot(id);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot(name);
                Debug.Log("[Main3D] 카드 이유 캡처 " + name + ": " + world.Characters.Get(id.Value).Name + " · "
                          + Talehold.View.Ui.ResidentCard.WhyLine(WhyOf(boot, world.Characters.Get(id.Value))));
            }
            boot.SelectForShot(null);

            // 말을 받는 중인 주민: 반나절까지 한 분씩 돌리며 찾는다
            Talehold.Sim.Core.CharacterId? listener = null;
            for (int k = 0; k < 12 * 60 && !listener.HasValue; k++)
            {
                world.Tick();
                foreach (var c in System.Linq.Enumerable.OrderBy(world.Characters.Present(), x => x.Id.Value))
                {
                    if (c.BusyUntilTick <= world.Clock.Tick) continue;
                    var why = WhyOf(boot, c);
                    if (why != null && why.Situation == "Listening") { listener = c.Id; break; }
                }
            }
            if (!listener.HasValue)
            {
                Debug.Log("[Main3D] 말을 받는 중인 주민을 반나절 안에 찾지 못했다");
                yield break;
            }
            boot.Info.Show(listener.Value, Talehold.View.Info.InfoPanel.Tab.Overview);
            boot.Info.RevealWhy(false);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("why_situation_listen");
            Debug.Log("[Main3D] 상황 문장 캡처: " + world.Characters.Get(listener.Value).Name + " · " + boot.Info.Info?.Why?.Text);
            boot.Info.Close();
            boot.SelectForShot(listener);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("why_situation_card");
            boot.SelectForShot(null);
        }
    }
}
