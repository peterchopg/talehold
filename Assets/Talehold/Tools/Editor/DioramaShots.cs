using System;
using System.IO;
using System.Linq;
using Talehold.Proto.Diorama;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 디오라마 시험 캡처(배치모드). 2D 비교·줌 3단·낮밤·네 방향·동작 표·말풍선 장면을 1920×1080으로 찍는다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.Snapshot -quit [-protoOut 폴더] [-noBuild]
    /// 기본 출력: docs/art/diorama-3d/
    /// </summary>
    public static partial class DioramaTools
    {
        const int W = 1920, H = 1080;

        [MenuItem("Talehold/디오라마 시험/스냅샷")]
        public static void Snapshot()
        {
            string outDir = Arg("-protoOut") ?? "docs/art/diorama-3d";
            Directory.CreateDirectory(outDir);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-noBuild") < 0) Build();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var d = Object.FindAnyObjectByType<DioramaDirector>();
            d.Init();
            var cam = d.CameraRig;
            var focus = new Vector3(13.5f, 0, 9.4f);

            void Pose(float t)
            {
                foreach (var r in d.Residents) Sample(d, r, r.BaseMotion, r.ArmsMotion, t);
            }

            // 1) 줌 3단 × 낮·밤 (지붕 자동 규칙: 기본·멀리는 덮임, 가까이는 걷힘)
            d.PlaceStart();
            Pose(0.3f);
            foreach (var (tag, hour) in new[] { ("day", 15.5f), ("night", 20.5f) })
            {
                d.Sky.Hour = hour;
                Shot(d, outDir, $"zoom_default_{tag}", focus, 25, cam.DefaultZoom01, null);
                if (tag == "day") LogHeights(d);
                Shot(d, outDir, $"zoom_far_{tag}", focus + new Vector3(0, 0, 0.5f), 25, 1f, null);
                Shot(d, outDir, $"zoom_close_{tag}", new Vector3(7.0f, 0, 9.4f), 25, 0f, null);
                Shot(d, outDir, $"zoom_default_open_{tag}", focus, 25, cam.DefaultZoom01, true);
            }
            d.Sky.Hour = 15.5f;

            // 2) 네 방향(벽 낮추기 규칙이 돌려도 성립하는지)
            for (int k = 0; k < 4; k++)
                Shot(d, outDir, $"rotate_{k * 90 + 25:000}", focus, 25 + k * 90, cam.DefaultZoom01 * 0.7f, true);

            // 3) 생활 장면 한 순간: 가론이 앉아 먹고 미라가 빵 바구니를 건넨다(말풍선 + 동기 아이콘)
            Moment(d);
            Shot(d, outDir, "scene_serve_default", focus, 25, cam.DefaultZoom01, true, layoutHud: true);
            Shot(d, outDir, "scene_serve_close", new Vector3(6.2f, 0, 8.9f), 25, 0.05f, true, layoutHud: true);

            // 4) 동작 표: 같은 클립을 세 명이 함께(합격 기준 나)
            MotionSheet(d, outDir);
            // 4b) VARCO 소품 검수(9.0.9 검수 다): 주민이 마당에 있을 때 화덕·빵 바구니·모루를 가까이서
            if (d.BasketOnTable != null) d.BasketOnTable.gameObject.SetActive(true);
            Shot(d, outDir, "varco_hearth_basket", new Vector3(6.4f, 0, 10.0f), 25, 0f, true);
            Shot(d, outDir, "varco_anvil", new Vector3(15.6f, 0, 10.2f), 25, 0f, true);
            if (d.BasketOnTable != null) d.BasketOnTable.gameObject.SetActive(false);
            // 5) 표정: 평온·기쁨·슬픔(얼굴이 보이게 카메라를 주민 앞쪽으로 돌린다)
            for (int e = 0; e < 3; e++)
            {
                foreach (var r in d.Residents) { Sample(d, r, "idle", "", 0.3f); r.SetExpression(e); }
                Shot(d, outDir, "face_" + new[] { "calm", "happy", "sad" }[e], new Vector3(12.0f, 0, 4.9f), 25, 0f, true);
            }
            Debug.Log("[Diorama] 스냅샷 끝: " + Path.GetFullPath(outDir));
        }

        static void Moment(DioramaDirector d)
        {
            var garon = d.R("garon"); var bron = d.R("bron"); var mira = d.R("mira");
            d.PlaceStart();
            garon.transform.SetPositionAndRotation(d.At("garon_seat"), d.RotAt("garon_seat"));
            Sample(d, garon, "sit", "eat", 0.35f);
            garon.SetExpression(1);
            mira.transform.SetPositionAndRotation(d.At("mira_serve"), d.RotAt("mira_serve"));
            Sample(d, mira, "idle", "carry", 0.3f);
            Sample(d, bron, "hammer", "", 0.45f);
            d.Hud.Init(d.CameraRig.GetComponent<Camera>());
            d.Hud.Say(mira, "갓 구운 빵이야.", 999);
            d.Hud.Motive(garon, 0);
            d.Hud.Motive(bron, 1);
        }

        static void MotionSheet(DioramaDirector d, string outDir)
        {
            var cam = d.CameraRig;
            d.Hud.ClearAll();
            // 식당 앞 마당에 셋을 나란히 세우고 동작마다 한 장
            var spots = new[] { new Vector3(10.6f, 0, 4.6f), new Vector3(12.0f, 0, 4.6f), new Vector3(13.4f, 0, 4.6f) };
            var face = Quaternion.Euler(0, 205, 0);
            foreach (var dk in d.Data.debugKeys)
            {
                for (int i = 0; i < d.Residents.Length; i++)
                {
                    var r = d.Residents[i];
                    r.transform.SetPositionAndRotation(spots[i], face);
                    Sample(d, r, dk.@base, dk.arms, dk.@base == "collapse" ? 0.98f : 0.35f);
                }
                string name = "motion_" + dk.key + "_" + dk.@base + (string.IsNullOrEmpty(dk.arms) ? "" : "+" + dk.arms);
                Shot(d, outDir, name, new Vector3(12.0f, 0, 5.0f), 25, 0.02f, true);
            }
        }

        static void Shot(DioramaDirector d, string outDir, string name, Vector3 target, float yaw, float zoom01, bool? roofOpen, bool layoutHud = false)
        {
            var rig = d.CameraRig;
            var cam = rig.GetComponent<Camera>();
            rig.Target = target;
            rig.Yaw = yaw;
            rig.SetZoomImmediate(zoom01);
            rig.Apply();
            d.Sky.Apply();
            cam.backgroundColor = d.Sky.BackgroundColor;
            foreach (var b in d.Buildings) { b.ForceOpen = roofOpen; b.Tick(10f); }
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            cam.targetTexture = rt;
            cam.aspect = (float)W / H;
            if (!layoutHud) d.Hud.ClearAll();
            d.Hud.Init(cam);
            d.Hud.Layout();
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(rt);
            string path = Path.Combine(outDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Diorama] 스냅샷 " + path);
        }

        static System.Collections.Generic.Dictionary<string, AnimationClip> _clips;

        /// <summary>
        /// 에디트 모드에서는 Animator가 자세를 계산하지 않으므로 클립을 직접 샘플한다.
        /// arms 층과 같은 규칙: 상체 클립을 먼저 샘플해 팔·머리 뼈를 기억하고, 온몸 클립 위에 그 뼈만 되돌린다(ArmsMask와 같은 뼈).
        /// </summary>
        static void Sample(DioramaDirector d, DioramaResident r, string baseId, string armsId, float t)
        {
            r.Pose(baseId, armsId, t);
            if (_clips == null)
                _clips = AssetDatabase.FindAssets("t:Model", new[] { KayKit + "/Animations" })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>())
                    .Where(c => !c.name.StartsWith("__preview"))
                    .GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
            AnimationClip Clip(string id)
            {
                var m = string.IsNullOrEmpty(id) ? null : d.Data.Motion(id);
                return m != null && _clips.TryGetValue(m.clip, out var c) ? c : null;
            }
            var go = r.gameObject;
            var baseClip = Clip(baseId);
            var armsClip = Clip(armsId);
            var saved = new System.Collections.Generic.List<(Transform, Vector3, Quaternion)>();
            if (armsClip != null)
            {
                armsClip.SampleAnimation(go, t * armsClip.length);
                var chest = Find(go.transform, "chest");
                foreach (var tr in chest.GetComponentsInChildren<Transform>())
                {
                    if (tr == chest) continue;
                    string n = tr.name;
                    if (n.StartsWith("upperarm") || n.StartsWith("lowerarm") || n.StartsWith("wrist") || n.StartsWith("hand") || n == "head")
                        saved.Add((tr, tr.localPosition, tr.localRotation));
                }
            }
            if (baseClip != null) baseClip.SampleAnimation(go, t * baseClip.length);
            foreach (var (tr, p, q) in saved) { tr.localPosition = p; tr.localRotation = q; }
        }

        /// <summary>기본 줌에서 주민 키(화면 px, 1080 기준)를 재서 로그·파일에 남긴다(9.0.2 기본 줌 80~100px 확인).</summary>
        static void LogHeights(DioramaDirector d)
        {
            var cam = d.CameraRig.GetComponent<Camera>();
            cam.aspect = (float)W / H;
            var sb = new System.Text.StringBuilder();
            foreach (var r in d.Residents)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var smr in r.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    // 스킨 메시를 지금 자세로 구워 실제 꼭짓점으로 잰다(bounds는 에디트 모드에서 크게 잡힌다)
                    var mesh = new Mesh();
                    smr.BakeMesh(mesh);
                    var verts = mesh.vertices;
                    for (int k = 0; k < verts.Length; k += 3)
                    {
                        var sp = cam.WorldToViewportPoint(smr.transform.TransformPoint(verts[k]));
                        lo = Mathf.Min(lo, sp.y); hi = Mathf.Max(hi, sp.y);
                    }
                    Object.DestroyImmediate(mesh);
                }
                sb.Append($"{r.DisplayName} {(hi - lo) * H:F0}px  ");
            }
            Debug.Log("[Diorama] 기본 줌 주민 키(1080p): " + sb);
            File.WriteAllText("Logs/diorama_heights.txt", sb.ToString());
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
