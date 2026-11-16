using System;
using System.IO;
using System.Linq;
using Talehold.Proto;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 3D 실내 비교 시험 장면 (09 9.9 실내 비교 시험). 배치모드에서도 부를 수 있다.
    ///   Unity.exe -batchmode -projectPath . -executeMethod Talehold.Tools.Editor.InteriorProtoTools.Snapshot -quit -protoOut 폴더
    /// 게임의 2D 렌더러는 그대로 두고, 파이프라인 렌더러 목록에 Universal Renderer를 하나 더 붙여 이 장면 카메라만 쓴다.
    /// </summary>
    public static class InteriorProtoTools
    {
        const string Dir = "Assets/Talehold/Proto/Interior3D";
        const string ScenePath = Dir + "/Interior3D.unity";
        const string RendererPath = Dir + "/ProtoUniversalRenderer.asset";
        const string LayoutPath = Dir + "/tavern.json";

        [MenuItem("Talehold/실내 비교 시험/장면 만들기")]
        public static void Setup()
        {
            int index = EnsureRenderer();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Interior Proto");
            var proto = go.AddComponent<InteriorProto>();
            proto.Layout = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutPath);
            proto.RendererIndex = index;
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[Proto] 장면 저장: {ScenePath} (렌더러 순번 {index}). 열고 Play: R 지붕, Q/E 돌리기, 휠 확대, 건물 위 마우스 = 지붕 걷기");
        }

        /// <summary>Universal Renderer 자산을 만들고 파이프라인 렌더러 목록에 없으면 붙인다. 순번을 돌려준다.</summary>
        static int EnsureRenderer()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, RendererPath);
                AssetDatabase.SaveAssets();
            }
            var pipeline = (GraphicsSettings.defaultRenderPipeline ?? QualitySettings.renderPipeline) as UniversalRenderPipelineAsset;
            if (pipeline == null) throw new InvalidOperationException("URP 파이프라인 자산을 찾지 못했습니다");
            var so = new SerializedObject(pipeline);
            var list = so.FindProperty("m_RendererDataList");
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) return i;
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            return list.arraySize - 1;
        }

        /// <summary>지붕 덮음 · 지붕 걷음 · 돌린 각도 · 가까이 · 둘 다 걷음 다섯 장을 찍는다.</summary>
        [MenuItem("Talehold/실내 비교 시험/스냅샷")]
        public static void Snapshot()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "proto3d");
            Directory.CreateDirectory(outDir);
            Setup();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto>();
            proto.Build();
            var center = proto.Target;

            Shot(proto, outDir, "1_roof_on", 0, 9f, center);
            proto.Opened.Add("tavern");
            Shot(proto, outDir, "2_roof_off", 0, 9f, center);
            Shot(proto, outDir, "3_rotated", 2, 9f, center);
            Shot(proto, outDir, "4_close", 0, 4.2f, center + new Vector3(-2.5f, 0, 1f));
            proto.Opened.Add("canteen");
            Shot(proto, outDir, "5_wide", 1, 13f, center + new Vector3(7f, 0, -2f));
        }

        static void Shot(InteriorProto proto, string outDir, string name, int yawStep, float zoom, Vector3 target)
        {
            const int width = 1600, height = 900;
            proto.YawStep = yawStep;
            proto.Zoom = zoom;
            proto.Target = target;
            proto.SnapCamera();
            proto.ApplyRoofs();
            var cam = proto.Camera;
            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt;
            cam.aspect = (float)width / height;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            string path = Path.Combine(outDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("[Proto] 스냅샷 " + Path.GetFullPath(path));
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
