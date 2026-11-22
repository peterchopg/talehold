using System;
using System.IO;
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
            // 일하는 주민 가까이(대조표: 비례·동작 식별)
            Shot(d, outDir, "t2_work_bron", new Vector3(15.4f, 0, 6.6f), 25, 0.0f, null);
            Shot(d, outDir, "t2_work_garon", new Vector3(20.0f, 0, 9.4f), 25, 0.0f, null);
            Shot(d, outDir, "t2_work_mira", new Vector3(12.2f, 0, 4.6f), 25, 0.0f, null);
            // 동작 표(H2): 같은 Humanoid 클립을 세 명이 함께
            T2MotionSheet(d, outDir);
            Debug.Log("[Trial2] 스냅샷 끝: " + Path.GetFullPath(outDir));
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
