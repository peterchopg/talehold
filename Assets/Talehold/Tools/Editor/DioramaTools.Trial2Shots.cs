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
    /// 2차 아트 시험 캡처(배치모드): 1차와 같은 구도(기본·멀리·가까이, 낮·밤)와 대조표(09 9.0.11)용 장면.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.DioramaTools.SnapshotTrial2 -quit [-protoOut 폴더] [-noBuild]
    /// 기본 출력: docs/art/scouring-trial-2/
    /// </summary>
    public static partial class DioramaTools
    {
        [MenuItem("Talehold/2차 아트 시험/스냅샷")]
        public static void SnapshotTrial2()
        {
            string outDir = Arg("-protoOut") ?? "docs/art/scouring-trial-2";
            Directory.CreateDirectory(outDir);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-noBuild") < 0) BuildTrial2();
            EditorSceneManager.OpenScene(T2Scene, OpenSceneMode.Single);
            var d = Object.FindAnyObjectByType<DioramaDirector>();
            d.Init();
            var cam = d.CameraRig;
            var focus = new Vector3(13.5f, 0, 9.4f);
            d.PlaceStart();
            foreach (var r in d.Residents) Sample(d, r, r.BaseMotion, r.ArmsMotion, 0.3f);
            foreach (var (tag, hour) in new[] { ("day", 15.5f), ("night", 20.5f) })
            {
                d.Sky.Hour = hour;
                Shot(d, outDir, $"t2_default_{tag}", focus, 25, cam.DefaultZoom01, null);
                Shot(d, outDir, $"t2_far_{tag}", focus + new Vector3(0, 0, 0.5f), 25, 1f, null);
                Shot(d, outDir, $"t2_close_{tag}", new Vector3(16.0f, 0, 9.4f), 25, 0.05f, null);
            }
            d.Sky.Hour = 15.5f;
            Shot(d, outDir, "t2_rotate_205", focus, 205, cam.DefaultZoom01, null);
            // 대조표 "빈 땅 40% 이하"(09 9.0.3)는 화면 기준이다: 기본 줌·기본 방위에서 비어 보이는 땅의 화면 비율
            var (ground, grass) = MeasureEmptyGround(d, focus, 25, cam.DefaultZoom01);
            File.WriteAllText(Path.Combine(outDir, "metrics.txt"), $"default_zoom_yaw25 empty_ground={ground:F3} empty_grass={grass:F3}" + Environment.NewLine);
            Debug.Log($"[Trial2] 화면 빈 땅 {ground:P0}, 빈 풀밭 {grass:P0} (기본 줌)");
            // 일하는 주민 가까이(대조표: 비례·동작 식별)
            Shot(d, outDir, "t2_work_bron", new Vector3(15.4f, 0, 6.6f), 25, 0.0f, null);
            Shot(d, outDir, "t2_work_garon", new Vector3(20.0f, 0, 9.4f), 25, 0.0f, null);
            Shot(d, outDir, "t2_work_mira", new Vector3(12.2f, 0, 4.6f), 25, 0.0f, null);
            // 동작 표(H2): 같은 Humanoid 클립을 세 명이 함께
            T2MotionSheet(d, outDir);
            Debug.Log("[Trial2] 스냅샷 끝: " + Path.GetFullPath(outDir));
        }

        /// <summary>
        /// 화면에서 "비어 보이는 땅" 비율. 지형만 흰색(빈 풀밭 모드는 풀 두 층만 흰색), 나머지 물체는 검정으로 다시 그려 센다.
        /// 풀 덩어리·꽃·길가 잔돌(Scatter, Edges)은 빈 땅 위의 장식이라 숨기고 센다.
        /// </summary>
        static (float ground, float grass) MeasureEmptyGround(DioramaDirector d, Vector3 target, float yaw, float zoom01)
        {
            var terrain = Object.FindAnyObjectByType<Terrain>();
            if (terrain == null) return (0, 0);
            var rig = d.CameraRig;
            var cam = rig.GetComponent<Camera>();
            rig.Target = target; rig.Yaw = yaw; rig.SetZoomImmediate(zoom01); rig.Apply();
            d.Hud.ClearAll();

            var td = terrain.terrainData;
            var origLayers = td.terrainLayers;
            float origBasemap = terrain.basemapDistance;
            var hidden = new System.Collections.Generic.List<GameObject>();
            foreach (var n in new[] { "Scatter", "Edges" })
            {
                var g = GameObject.Find(n);
                if (g != null && g.activeSelf) { g.SetActive(false); hidden.Add(g); }
            }
            var black = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            black.SetColor("_BaseColor", Color.black);
            var swapped = new System.Collections.Generic.List<(Renderer r, Material[] m)>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                swapped.Add((r, r.sharedMaterials));
                r.sharedMaterials = r.sharedMaterials.Select(_ => black).ToArray();
            }
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled).ToArray();
            foreach (var l in lights) l.enabled = false;
            var vols = Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None).Where(v => v.enabled).ToArray();
            foreach (var v in vols) v.enabled = false;
            var amb = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;
            RenderSettings.fog = false;
            var bg = cam.backgroundColor;
            cam.backgroundColor = Color.black;
            terrain.basemapDistance = 10000f;

            Texture2D Solid(Color c) { var t = new Texture2D(4, 4); t.SetPixels(Enumerable.Repeat(c, 16).ToArray()); t.Apply(); return t; }
            var white = Solid(Color.white); var dark = Solid(Color.black);
            float Count(bool grassOnly)
            {
                td.terrainLayers = origLayers.Select((l, i) => new TerrainLayer
                {
                    diffuseTexture = !grassOnly || i <= 1 ? white : dark,
                    tileSize = l.tileSize,
                    smoothness = 0, metallic = 0,
                }).ToArray();
                const int w = 480, h = 270;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                cam.targetTexture = rt; cam.aspect = (float)w / h;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                cam.targetTexture = null; RenderTexture.active = null;
                int on = tex.GetPixels().Count(c => c.grayscale > 0.35f);
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
                return on / (float)(w * h);
            }
            float ground = Count(false), grass = Count(true);

            td.terrainLayers = origLayers;
            terrain.basemapDistance = origBasemap;
            foreach (var (r, m) in swapped) r.sharedMaterials = m;
            foreach (var l in lights) l.enabled = true;
            foreach (var v in vols) v.enabled = true;
            (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog) = amb;
            cam.backgroundColor = bg;
            foreach (var g in hidden) g.SetActive(true);
            Object.DestroyImmediate(black); Object.DestroyImmediate(white); Object.DestroyImmediate(dark);
            d.Sky.Apply();
            return (ground, grass);
        }

        static void T2MotionSheet(DioramaDirector d, string outDir)
        {
            PrepareTrial2Animations();
            var rs = new System.Collections.Generic.List<T2Resident>();
            foreach (var id in new[] { "garon", "bron", "mira" })
            {
                var go = GameObject.Find("T2_" + id);
                if (go != null) rs.Add(new T2Resident { Id = id, Go = go, Animator = go.GetComponent<Animator>() });
            }
            if (rs.Count == 0) return;
            var spots = new[] { new Vector3(10.4f, 0, 4.4f), new Vector3(12.0f, 0, 4.4f), new Vector3(13.6f, 0, 4.4f) };
            foreach (var clip in new[] { "Idle_A", "Walking_A", "Hammering", "Digging", "Holding_A", "Interact", "Cheering", "Sit_Floor_Idle" })
            {
                for (int i = 0; i < rs.Count; i++) PoseHumanoid(rs[i], clip, 0.35f, spots[i], 25);
                Shot(d, outDir, "t2_motion_" + clip, new Vector3(12.0f, 0, 4.9f), 25, 0.02f, null);
            }
        }
    }
}
