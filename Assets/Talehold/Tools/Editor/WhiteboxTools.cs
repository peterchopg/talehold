using System;
using System.IO;
using System.Linq;
using Talehold.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 화이트박스 장면 도구. 배치모드에서도 부를 수 있다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.WhiteboxTools.SetupMainScene -quit
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.WhiteboxTools.Snapshot -quit -snapshotPath out.png -snapshotTicks 120
    /// </summary>
    public static class WhiteboxTools
    {
        sealed class MotionFixtureCommand : Talehold.Sim.Core.Command
        {
            public Talehold.Sim.Core.CharacterId Who;
            public string Motion;
        }

        const string MainScene = "Assets/Scenes/Main.unity";
        const string RunnerName = "Talehold";

        /// <summary>Main 장면에 SimRunner + WhiteboxBootstrap 오브젝트를 둔다. 이미 있으면 그대로 둔다.</summary>
        [MenuItem("Talehold/화이트박스/Main 장면에 러너 추가")]
        public static void SetupMainScene()
        {
            var scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            if (UnityEngine.Object.FindAnyObjectByType<SimRunner>() == null)
            {
                var go = new GameObject(RunnerName);
                go.AddComponent<SimRunner>();
                go.AddComponent<WhiteboxBootstrap>();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[Whitebox] Main 장면에 러너를 추가했습니다");
            }
            else
            {
                Debug.Log("[Whitebox] 러너가 이미 있습니다");
            }
        }

        /// <summary>
        /// 장면을 저장하지 않고 열어 화면을 만들고, 정해진 틱만큼 돌린 뒤 카메라 화면을 PNG로 저장한다.
        /// 명령줄 인자: -snapshotPath 경로 (기본 Temp/whitebox.png), -snapshotTicks 틱 수 (기본 120).
        /// </summary>
        [MenuItem("Talehold/화이트박스/스냅샷")]
        public static void Snapshot()
        {
            string path = Arg("-snapshotPath") ?? Path.Combine("Temp", "whitebox.png");
            int ticks = int.TryParse(Arg("-snapshotTicks"), out var t) ? t : 120;

            EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<WhiteboxBootstrap>();
            if (bootstrap == null) throw new InvalidOperationException("Main 장면에 WhiteboxBootstrap이 없습니다. SetupMainScene을 먼저 부르세요");
            // -snapshot3d: 도트 3D 화면으로 찍는다 (09 9.17). -snapshotScale n: 배율(기본 world3d.defaultScale)
            bool view3d = Environment.GetCommandLineArgs().Contains("-snapshot3d");
            WhiteboxBootstrap.ForceWorld3d = view3d;
            WhiteboxBootstrap.ForcePixel2d = Environment.GetCommandLineArgs().Contains("-snapshot2d"); // 등각 도트 2D (09 9.19)
            bool built = bootstrap.Build();
            WhiteboxBootstrap.ForceWorld3d = false;
            WhiteboxBootstrap.ForcePixel2d = false;
            if (!built) throw new InvalidOperationException("런을 만들지 못했습니다(데이터 오류)");
            var runner = bootstrap.GetComponent<SimRunner>();
            for (int i = 0; i < ticks; i++)
            {
                runner.World.Tick();
                bootstrap.Refresh();
            }
            // 실제 생활 진행에서 요청한 주민·동작이 나타나는 순간을 찾는다.
            string motionId = Arg("-snapshotMotion"), residentId = Arg("-snapshotResident");
            Talehold.Sim.Characters.Character motionResident = null;
            if (motionId != null && residentId != null)
            {
                motionResident = runner.World.Characters.All.First(c => c.ArchetypeId == residentId);
                bool fixture = Environment.GetCommandLineArgs().Contains("-snapshotFixture");
                if (fixture)
                {
                    // 저장하지 않는 확인용 런에만 등록한다. 게임의 AI·데이터는 바꾸지 않는다.
                    runner.World.Commands.Register<MotionFixtureCommand>((w, cmd) =>
                    {
                        var c = w.Characters.Get(cmd.Who);
                        var def = runner.Data.Actions.First(a => a.Motion == cmd.Motion);
                        string place = def.Exec.Place;
                        if (w.Map.Def.Workplaces.TryGetValue(place, out var points) && points.Count > 0)
                            c.Position = Talehold.Data.Tile.From(points[c.Id.Value % points.Count]);
                        Talehold.Sim.AI.LifeActionSystem.Start(w, c, def, runner.Data);
                        new Talehold.Sim.AI.LifeActionSystem(runner.Data).Tick(w);
                        return Talehold.Sim.Core.CommandResult.Ok();
                    });
                    runner.World.Enqueue(new MotionFixtureCommand { Who = motionResident.Id, Motion = motionId });
                    runner.World.Tick();
                    bootstrap.Refresh();
                    runner.World.Tick(); // 보간의 출발점도 확인용 위치로 맞춘다.
                    bootstrap.Refresh();
                    Debug.Log("[MotionSnapshot] FIXTURE (AI 선택 증거 아님)");
                }
                bool found = false;
                for (int guard = 0; guard < 10080; guard++)
                {
                    var state = Talehold.View.World3D.ResidentMotion.State(runner.World, motionResident, runner.Data, motionResident.Move.Moving);
                    if (!state.Hidden && !state.Walking && state.Action == motionId) { found = true; break; }
                    runner.World.Tick();
                    bootstrap.Refresh();
                }
                if (!found) throw new InvalidOperationException("생활 동작을 찾지 못했습니다: " + residentId + "/" + motionId);
                bootstrap.Refresh();
                Debug.Log("[MotionSnapshot] " + residentId + "/" + motionId + " @" + runner.World.Clock);
            }
            // -snapshotDecision n: 결정이 생길 때까지 최대 n틱 더 돌리고 첫 결정 창을 연다 / -snapshotInbox: 알림함을 연다 (07 7.6 W6 UI 3차)
            if (int.TryParse(Arg("-snapshotDecision"), out var decisionTicks))
            {
                var w = runner.World;
                for (int i = 0; i < decisionTicks && w.Decisions.Items.Count == 0; i++) w.Tick();
                var first = w.Decisions.Inbox.FirstOrDefault();
                Debug.Log("[Whitebox] 결정 " + (first != null ? first.Storylet.Id + " @" + w.Clock : "없음"));
                bootstrap.Refresh();
                if (first != null) bootstrap.Decisions.Open(first.Id);
            }
            if (Environment.GetCommandLineArgs().Contains("-snapshotInbox")) bootstrap.Decisions.ToggleInbox();
            // -snapshotJobs: 직무 보드를 열고 -snapshotSelect 주민을 고른다 (07 7.5 W6 UI 3차)
            bool snapshotJobs = Environment.GetCommandLineArgs().Contains("-snapshotJobs");
            // -snapshotAlert: 다음 경보(WaveAlert)까지 돌린다 (07 7.9 W6 UI 3차)
            if (Environment.GetCommandLineArgs().Contains("-snapshotAlert"))
            {
                var w = runner.World;
                for (int guard = 0; guard < 200000 && w.Run.Phase != Talehold.Sim.Run.RunPhase.WaveAlert; guard++) w.Tick();
                bootstrap.Refresh();
            }
            // -snapshotBattleSteps n: 다음 웨이브까지 돌리고(경보는 기본 배치로 확정) 전투 n스텝 뒤를 찍는다
            if (int.TryParse(Arg("-snapshotBattleSteps"), out var battleSteps))
            {
                var w = runner.World;
                for (int guard = 0; guard < 200000 && w.Run.Phase != Talehold.Sim.Run.RunPhase.Battle; guard++)
                {
                    if (w.Run.Phase == Talehold.Sim.Run.RunPhase.WaveAlert) w.Enqueue(new Talehold.Sim.Run.ConfirmDeploymentCommand());
                    w.Tick();
                }
                for (int i = 0; i < battleSteps && w.Run.Phase == Talehold.Sim.Run.RunPhase.Battle; i++)
                {
                    w.Tick();
                    bootstrap.Refresh();
                }
                Debug.Log("[Whitebox] " + Talehold.View.Battle.PhasePanel.BattleText(w, runner.Data));
            }
            // HUD 카드가 보이게 주민 한 명을 고른다(-snapshotSelect 번호, 기본 0)
            int pick = int.TryParse(Arg("-snapshotSelect"), out var sel) ? sel : 0;
            var residents = runner.World.Characters.All.Where(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList();
            if (motionResident != null) pick = residents.FindIndex(c => c.Id == motionResident.Id);
            if (pick >= 0 && pick < residents.Count) bootstrap.Markers.Selected = residents[pick].Id;
            // 렌더 크기를 먼저 정해야 HUD 패널 영역(말풍선 HUD 피하기)이 그림과 맞는다
            const int width = 1600, height = 900;
            var camera = bootstrap.Camera;
            var rt = new RenderTexture(width, height, 24);
            camera.targetTexture = rt;
            camera.aspect = (float)width / height;
            bootstrap.Refresh();
            bootstrap.Hud?.Refresh(true);
            Canvas.ForceUpdateCanvases();
            // -snapshotInfo n: 고른 주민의 정보창을 n번 탭(0 개요, 1 관계, 2 인생 기록)으로 연다 (07 7.8 W6 UI 3차)
            if (int.TryParse(Arg("-snapshotInfo"), out var infoTab) && bootstrap.Markers.Selected.HasValue)
            {
                bootstrap.InfoPanel.Current = (Talehold.View.Info.InfoPanel.Tab)infoTab;
                bootstrap.InfoPanel.Show(bootstrap.Markers.Selected.Value);
                Canvas.ForceUpdateCanvases();
            }
            // -snapshotDeploy: 배치 화면을 열고 -snapshotSelect 주민을 고른다 (07 7.9 W6 배치 화면 1차)
            if (Environment.GetCommandLineArgs().Contains("-snapshotDeploy"))
            {
                bootstrap.Deployment.OpenForSnapshot(pick >= 0 && pick < residents.Count ? residents[pick].Id : (Talehold.Sim.Core.CharacterId?)null);
                Canvas.ForceUpdateCanvases();
            }
            if (snapshotJobs)
            {
                bootstrap.Jobs.OpenForSnapshot(pick >= 0 && pick < residents.Count ? residents[pick].Id : (Talehold.Sim.Core.CharacterId?)null);
                Canvas.ForceUpdateCanvases();
            }
            bootstrap.Refresh(); // 배치된 HUD 패널을 보고 말풍선을 다시 놓는다

            // -snapshotZoom n: 카메라 확대(직교 크기)와 고른 주민 중심
            if (float.TryParse(Arg("-snapshotZoom"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zoom))
            {
                camera.orthographicSize = zoom;
                var at = bootstrap.Markers.Selected.HasValue ? bootstrap.Markers.PositionOf(bootstrap.Markers.Selected.Value) : null;
                if (at.HasValue) camera.transform.position = new Vector3(at.Value.x, at.Value.y - zoom * 0.15f, camera.transform.position.z);
                bootstrap.Refresh(); // 글자 배율을 새 확대에 맞춘다
                Canvas.ForceUpdateCanvases();
            }
            Texture2D tex;
            if (bootstrap.Pixel != null)
            {
                int scale = int.TryParse(Arg("-snapshotScale"), out var sc) ? sc : runner.Data.Balance.World3d.DefaultScale;
                // 고른 주민이 있으면 그 주민을 가운데에 (09 9.17 2단계)
                if (bootstrap.Markers.Selected.HasValue && bootstrap.Residents3D != null)
                {
                    var at = bootstrap.Residents3D.PositionOf(bootstrap.Markers.Selected.Value);
                    if (at.HasValue) bootstrap.Pixel.Target = at.Value;
                }
                // -snapshotTile x,y: 주민 선택과 무관하게 실제 게임 카메라를 해당 칸에 둔다.
                var tileArg = Arg("-snapshotTile")?.Split(',');
                if (tileArg != null && tileArg.Length == 2 &&
                    int.TryParse(tileArg[0], out var tileX) && int.TryParse(tileArg[1], out var tileY))
                    bootstrap.Pixel.Target = bootstrap.Pixel.Flat
                        ? Talehold.View.World3D.World2dPlan.ToWorld(tileX, tileY)
                        : Talehold.View.World3D.World3dPlan.ToWorld(tileX, tileY);
                camera.targetTexture = null;
                bootstrap.Pixel.ScreenOverride = new Vector2Int(1920, 1080); // 머리 위 점·말풍선 자리를 캡처 크기로 계산
                while (bootstrap.Pixel.Scale != scale && runner.Data.Balance.World3d.Scales.Contains(scale))
                    bootstrap.Pixel.StepScale(scale > bootstrap.Pixel.Scale ? 1 : -1);
                bootstrap.Pixel.Apply();
                tex = bootstrap.Pixel.Capture(1920, 1080, scale);
                // 화면 오버레이(말풍선·아이콘, HUD)는 카메라 렌더에 안 찍히므로 임시 카메라로 덧그린다 (09 9.17 3단계)
                var canvases = new System.Collections.Generic.List<Canvas>();
                if (bootstrap.Overlay3D != null) canvases.Add(bootstrap.Overlay3D.Canvas);
                if (bootstrap.Hud != null && !Environment.GetCommandLineArgs().Contains("-snapshotNoHud")) canvases.Add(bootstrap.Hud.Canvas);
                tex = ComposeUi(tex, canvases, bootstrap);
            }
            else
            {
                camera.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
            }
            camera.targetTexture = null;
            RenderTexture.active = null;

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log($"[Whitebox] {runner.World.Clock} 스냅샷 저장: {Path.GetFullPath(path)}");

            // IMGUI 패널은 카메라 렌더에 안 찍히므로 알림 피드는 글로 남긴다.
            var feed = bootstrap.FeedPanel.Feed.Items.Select(i => $"{(i.Highlight ? "★ " : "")}{i.Label(runner.Data.Strings)}");
            File.WriteAllLines(Path.ChangeExtension(path, ".feed.txt"), feed);
            var strings = runner.Data.Strings;
            var portraits = bootstrap.PortraitPanel.Rows.Select(r => r.Label(strings) + string.Concat(r.WarningLabels(strings).Select(w => " !" + w)));
            File.WriteAllLines(Path.ChangeExtension(path, ".portraits.txt"), portraits);

            // 정보창(07 7.8): 인생 기록이 가장 긴 주민 한 명
            var who = runner.World.Characters.All.OrderByDescending(c => runner.World.Log.Permanent.Count(e => e.Actors.Contains(c.Id))).First();
            var info = Talehold.View.Info.ResidentInfo.Build(runner.World, runner.Data, who.Id);
            var lines = new System.Collections.Generic.List<string> { info.Header, info.Action };
            lines.AddRange(info.ActionWhy.Select(l => "  " + l));
            lines.Add(info.Mood);
            lines.AddRange(info.MoodFactors.Select(l => "  " + l));
            lines.AddRange(info.Needs.Select(n => $"{n.label} {n.value:0}"));
            lines.Add(info.Loyalty);
            lines.AddRange(info.LoyaltyWhy.Select(l => "  " + l));
            lines.Add(info.Stress);
            lines.AddRange(info.StressWhy.Select(l => "  " + l));
            lines.Add(info.Wallet);
            if (info.Arrears != null) lines.Add(info.Arrears);
            lines.Add("");
            foreach (var r in info.Relations) lines.Add($"{r.Text}  {r.Axes}  {r.Recent}");
            lines.Add("");
            lines.Add(info.LifeTitle);
            foreach (var l in info.Life)
            {
                lines.Add($"{l.Day}일  {l.Text}{(l.Star ? "  ★" : "")}");
                lines.AddRange(l.Causes.Select(c => "    " + c.Text));
            }
            File.WriteAllLines(Path.ChangeExtension(path, ".info.txt"), lines);
            foreach (var c in runner.World.Characters.All)
            {
                Debug.Log($"[Whitebox] {c.Id.Value} {c.Name} {c.JobId} [{string.Join(",", c.Traits)}] {c.Position} {c.Action?.Def.Id ?? "-"} 이동 중 {c.Move.Moving}");
                if (c.Traces == null) continue;
                for (int i = 0; i < c.Traces.Count; i++)
                {
                    var trace = c.Traces[i];
                    Debug.Log($"[Whitebox]   {trace.Tick % 1440 / 60:00}:{trace.Tick % 60:00} {trace.Chosen} / {trace.RunnerUp} · {string.Join(", ", trace.Chosen.Factors)}");
                }
            }
        }

        /// <summary>
        /// 도형 초상화 표 (09 9.8 W6 도형 초상화): 원형(줄) × 감정(칸)을 한 장의 PNG로. -sheetPath 경로 (기본 Temp/portraits.png).
        /// </summary>
        [MenuItem("Talehold/화이트박스/도형 초상화 표")]
        public static void PortraitSheet()
        {
            string path = Arg("-sheetPath") ?? Path.Combine("Temp", "portraits.png");
            var result = Talehold.Data.DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid) throw new InvalidOperationException("데이터 오류");
            var data = result.Data;
            var art = data.Balance.PlaceholderArt;
            var people = data.Archetypes.OrderBy(a => a.Id, StringComparer.Ordinal).Take(4).ToList();
            var emotions = Talehold.Data.EmotionIds.All;
            int w = Talehold.View.Portraits.PlaceholderPortrait.W, h = Talehold.View.Portraits.PlaceholderPortrait.H;
            var sheet = new Texture2D(w * emotions.Length, h * people.Count, TextureFormat.RGBA32, false);
            var back = Enumerable.Repeat(new Color32(222, 205, 170, 255), sheet.width * sheet.height).ToArray();
            sheet.SetPixels32(back);
            for (int row = 0; row < people.Count; row++)
                for (int col = 0; col < emotions.Length; col++)
                {
                    var a = people[row];
                    var job = data.Jobs.Count > 0 ? data.Jobs[(row * 3) % data.Jobs.Count].Id : null;
                    var sprite = Talehold.View.Portraits.PlaceholderPortrait.Get(art, a.Id, a.Race, job, emotions[col]);
                    var px = sprite.texture.GetPixels32();
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            var p = px[y * w + x];
                            if (p.a == 0) continue;
                            int sx = col * w + x, sy = (people.Count - 1 - row) * h + y;
                            var under = sheet.GetPixel(sx, sy);
                            sheet.SetPixel(sx, sy, Color.Lerp(under, p, p.a / 255f));
                        }
                }
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Debug.Log($"[Whitebox] 도형 초상화 표 → {path} ({string.Join(", ", emotions)})");
        }

        /// <summary>
        /// 캡처한 그림 위에 오버레이 캔버스들을 덧그린다: 같은 크기 렌더 텍스처에 그림을 깔고, 캔버스를 잠시 화면 카메라 모드로 바꿔
        /// 맵이 없는 곳을 보는 임시 카메라(지우지 않음)로 그린다.
        /// </summary>
        static Texture2D ComposeUi(Texture2D baseTex, System.Collections.Generic.List<Canvas> canvases, WhiteboxBootstrap bootstrap)
        {
            if (canvases.Count == 0) return baseTex;
            int w = baseTex.width, h = baseTex.height;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); // 투명 바탕에 UI만 그린 뒤 CPU로 합친다
            var camGo = new GameObject("Snapshot UI Camera");
            camGo.transform.position = new Vector3(0f, -5000f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.orthographic = true;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 10f;
            cam.targetTexture = rt;
            var modes = canvases.Select(c => (c, c.renderMode, c.worldCamera, c.planeDistance)).ToList();
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases();
            bootstrap.Refresh(); // 캔버스 크기가 바뀐 뒤 자리를 다시 잡는다
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var ui = new Texture2D(w, h, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            ui.Apply();
            RenderTexture.active = null;
            var basePx = baseTex.GetPixels32();
            var uiPx = ui.GetPixels32();
            for (int i = 0; i < basePx.Length; i++)
            {
                float a = uiPx[i].a / 255f;
                if (a <= 0f) continue;
                basePx[i] = Color32.Lerp(basePx[i], new Color32(uiPx[i].r, uiPx[i].g, uiPx[i].b, 255), a);
            }
            var outTex = new Texture2D(w, h, TextureFormat.RGB24, false);
            outTex.SetPixels32(basePx);
            outTex.Apply();
            foreach (var (c, mode, wc, pd) in modes) { c.renderMode = mode; c.worldCamera = wc; c.planeDistance = pd; }
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(rt);
            return outTex;
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
