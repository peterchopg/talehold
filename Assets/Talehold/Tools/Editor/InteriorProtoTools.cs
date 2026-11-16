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
            proto.PropModels = LoadPropModels();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[Proto] 장면 저장: {ScenePath} (렌더러 순번 {index}). 열고 Play: R 지붕, Q/E 돌리기, 휠 확대, 건물 위 마우스 = 지붕 걷기");
        }

        const string PropsDir = "Assets/Art/Props3D";

        /// <summary>
        /// 3D 배경 모델 (09 9.15): Props3D/{id}/{id}.fbx마다 축 변환을 굽고 내장 텍스처를 Textures/로 꺼낸 뒤 목록으로 돌려준다.
        /// </summary>
        static System.Collections.Generic.List<PropModel> LoadPropModels()
        {
            var list = new System.Collections.Generic.List<PropModel>();
            if (!AssetDatabase.IsValidFolder(PropsDir)) return list;
            foreach (var dir in AssetDatabase.GetSubFolders(PropsDir).OrderBy(d => d, StringComparer.Ordinal))
            {
                string id = Path.GetFileName(dir);
                string fbx = dir + "/" + id + ".fbx";
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null) continue;
                string texDir = dir + "/Textures";
                if (!imp.bakeAxisConversion || !AssetDatabase.IsValidFolder(texDir))
                {
                    imp.bakeAxisConversion = true;
                    if (!AssetDatabase.IsValidFolder(texDir)) AssetDatabase.CreateFolder(dir, "Textures");
                    imp.ExtractTextures(texDir);
                    AssetDatabase.Refresh();
                    imp.SaveAndReimport();
                }
                var tex = AssetDatabase.FindAssets("t:Texture2D", new[] { texDir })
                    .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(t => t != null && !t.name.Contains("normal"));
                list.Add(new PropModel { id = id, prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbx), texture = tex });
            }
            Debug.Log("[Proto] 3D 배경 모델 " + list.Count + "개: " + string.Join(", ", list.Select(m => m.id)));
            return list;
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
            proto.PixelLook = false; // 1단계 매끈한 3D 그대로 (도트 렌더는 SnapshotPixel)
            proto.Style = InteriorProto.CharacterStyle.Mesh;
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

        /// <summary>
        /// 4단계 도트 렌더 시험: 낮은 해상도(1920×1080 ÷ 배율)로 그려 정수배로 키운다. A안 도트 스프라이트, B안 도형 3D.
        /// </summary>
        [MenuItem("Talehold/실내 비교 시험/도트 스냅샷")]
        public static void SnapshotPixel()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "protopx");
            Directory.CreateDirectory(outDir);
            Setup();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto>();
            proto.PixelLook = true;
            foreach (var style in new[] { InteriorProto.CharacterStyle.Sprite, InteriorProto.CharacterStyle.Mesh })
            {
                proto.Style = style;
                proto.Opened.Clear();
                proto.Build();
                var center = proto.Target;
                string tag = style == InteriorProto.CharacterStyle.Sprite ? "A" : "B";
                if (style == InteriorProto.CharacterStyle.Sprite) ShotPixel(proto, outDir, tag + "_1_roof_on", 3, 0, center);
                proto.Opened.Add("tavern");
                ShotPixel(proto, outDir, tag + "_2_roof_off", 3, 0, center);
                ShotPixel(proto, outDir, tag + "_4_close", 4, 0, center + new Vector3(-2.5f, 0, 1f));
                if (style == InteriorProto.CharacterStyle.Sprite)
                {
                    ShotPixel(proto, outDir, tag + "_3_rotated", 3, 2, center);
                    proto.Opened.Add("canteen");
                    ShotPixel(proto, outDir, tag + "_5_wide", 2, 1, center + new Vector3(7f, 0, -2f));
                }
            }
        }

        /// <summary>
        /// 도트 시트 비교: -protoSheet 시트 경로(프로젝트 기준), -protoTag 이름. 렌더 한 칸 = 1/32(시트 32×48 칸에 맞춤).
        /// 모든 도트 캐릭터가 같은 시트를 쓴다. 지붕 걷음 ×3, 가까이 ×4 두 장.
        /// </summary>
        public static void SnapshotSheet()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "protosheet");
            string sheet = Arg("-protoSheet");
            string tag = Arg("-protoTag") ?? "sheet";
            Directory.CreateDirectory(outDir);
            Setup();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto>();
            proto.PixelLook = true;
            proto.Style = InteriorProto.CharacterStyle.Sprite;
            proto.LayoutOverride = layout =>
            {
                layout.pixel.sheet = sheet;
                layout.pixel.unitsPerTexel = 1f / 32f;
                layout.pixel.spritePpu = 32;
                layout.pixel.outlineWidth = 0.03f;
            };
            proto.Build();
            var center = proto.Target;
            proto.Opened.Add("tavern");
            ShotPixel(proto, outDir, tag + "_roof_off_x3", 3, 0, center + new Vector3(0f, 0, 0.5f));
            ShotPixel(proto, outDir, tag + "_close_x4", 4, 0, center + new Vector3(1.5f, 0, 2f));
        }

        /// <summary>원형 시트(09 9.14)로 선술집 주민을 세운다: 지붕 걷음 ×3, 가까이 ×4, 180° 돌림 ×3, 두 건물 ×2.</summary>
        [MenuItem("Talehold/실내 비교 시험/원형 시트 스냅샷")]
        public static void SnapshotCast()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "protocast");
            Directory.CreateDirectory(outDir);
            Setup();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto>();
            proto.PixelLook = true;
            proto.Style = InteriorProto.CharacterStyle.Sprite;
            proto.LayoutOverride = layout =>
            {
                layout.pixel.useCast = true;
                layout.pixel.unitsPerTexel = 1f / 32f;
                layout.pixel.spritePpu = 32;
                layout.pixel.outlineWidth = 0.03f;
            };
            proto.Build();
            var center = proto.Target;
            ShotPixel(proto, outDir, "cast_roof_on_x2", 2, 0, center + new Vector3(6f, 0, -1.5f));
            proto.Opened.Add("tavern");
            ShotPixel(proto, outDir, "cast_roof_off_x3", 3, 0, center + new Vector3(0f, 0, 0.5f));
            ShotPixel(proto, outDir, "cast_close_x4", 4, 0, center + new Vector3(1.5f, 0, 2f));
            ShotPixel(proto, outDir, "cast_rotated_x3", 3, 2, center + new Vector3(0f, 0, 0.5f));
            proto.Opened.Add("canteen");
            ShotPixel(proto, outDir, "cast_wide_x2", 2, 0, center + new Vector3(6f, 0, -1.5f));
        }

        /// <summary>외부 3D 모델 비교: -protoModel 에셋 경로. 도형 사람 자리에 모델을 세우고 도트 렌더로 찍는다.</summary>
        public static void SnapshotModel()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "protomodel");
            string tag = Arg("-protoTag") ?? "model";
            Directory.CreateDirectory(outDir);
            Setup();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto>();
            proto.PixelLook = true;
            proto.Style = InteriorProto.CharacterStyle.Mesh;
            string modelPath = Arg("-protoModel");
            // FBX: 축 변환을 굽고(Z 위 → Y 위), 내장 텍스처를 꺼낸다
            var imp = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            string texDir = Path.GetDirectoryName(modelPath).Replace('\\', '/') + "/Textures";
            if (!imp.bakeAxisConversion || !AssetDatabase.IsValidFolder(texDir))
            {
                imp.bakeAxisConversion = true;
                if (!AssetDatabase.IsValidFolder(texDir)) AssetDatabase.CreateFolder(Path.GetDirectoryName(modelPath).Replace('\\', '/'), "Textures");
                imp.ExtractTextures(texDir);
                AssetDatabase.Refresh();
                imp.SaveAndReimport();
            }
            proto.ModelTexture = AssetDatabase.FindAssets("t:Texture2D", new[] { texDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
            Debug.Log("[Proto] 모델 텍스처 " + (proto.ModelTexture != null ? proto.ModelTexture.name : "없음"));
            proto.ModelOverride = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (proto.ModelOverride == null) throw new InvalidOperationException("모델을 찾지 못했습니다: " + Arg("-protoModel"));
            proto.LayoutOverride = layout => { layout.pixel.unitsPerTexel = 1f / 32f; layout.pixel.outlineWidth = 0.03f; };
            proto.Build();
            var center = proto.Target;
            proto.Opened.Add("tavern");
            ShotPixel(proto, outDir, tag + "_roof_off_x3", 3, 0, center + new Vector3(0f, 0, 0.5f));
            ShotPixel(proto, outDir, tag + "_close_x4", 4, 0, center + new Vector3(1.5f, 0, 2f));
        }

        static void ShotPixel(InteriorProto proto, string outDir, string name, int scale, int yawStep, Vector3 target)
        {
            const int outW = 1920, outH = 1080;
            int w = outW / scale, h = outH / scale;
            proto.YawStep = yawStep;
            proto.Zoom = proto.ZoomForTexels(h);
            proto.Target = target;
            proto.SnapCamera();
            proto.ApplyRoofs();
            var cam = proto.Camera;
            var rt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Point };
            cam.targetTexture = rt;
            cam.aspect = (float)w / h;
            cam.Render();
            RenderTexture.active = rt;
            var low = new Texture2D(w, h, TextureFormat.RGB24, false);
            low.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            low.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            // 정수배 최근접 확대
            var src = low.GetPixels32();
            var dst = new Color32[outW * outH];
            for (int y = 0; y < outH; y++)
                for (int x = 0; x < outW; x++)
                    dst[y * outW + x] = src[(y / scale) * w + (x / scale)];
            var big = new Texture2D(outW, outH, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            string path = Path.Combine(outDir, name + ".png");
            File.WriteAllBytes(path, big.EncodeToPNG());
            Debug.Log("[Proto] 도트 스냅샷 " + Path.GetFullPath(path));
        }

        const string Scene2DPath = Dir + "/Interior2D.unity";

        /// <summary>2단계 2D 대응 장면: 같은 tavern.json을 게임의 2D 쿼터뷰 방식으로 (09 9.9 실내 비교 시험).</summary>
        [MenuItem("Talehold/실내 비교 시험/2D 장면 만들기")]
        public static void Setup2D()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var proto = new GameObject("Interior Proto 2D").AddComponent<InteriorProto2D>();
            proto.Layout = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutPath);
            proto.RendererIndex = 0; // 게임의 2D 렌더러
            EditorSceneManager.SaveScene(scene, Scene2DPath);
            Debug.Log($"[Proto2D] 장면 저장: {Scene2DPath}. 열고 Play: R 지붕, 휠 확대, 건물 위 마우스 = 지붕 걷기 (돌리기 없음)");
        }

        /// <summary>3D 스냅샷과 같은 구도(직교 크기 × 0.707)로 네 장. 2D는 돌리기가 없어 3_rotated는 찍지 않는다.</summary>
        [MenuItem("Talehold/실내 비교 시험/2D 스냅샷")]
        public static void Snapshot2D()
        {
            string outDir = Arg("-protoOut") ?? Path.Combine("Temp", "proto2d");
            Directory.CreateDirectory(outDir);
            Setup2D();
            EditorSceneManager.OpenScene(Scene2DPath, OpenSceneMode.Single);
            var proto = UnityEngine.Object.FindAnyObjectByType<InteriorProto2D>();
            proto.Build();
            const float k = 0.7071f;
            Shot2D(proto, outDir, "1_roof_on", 9f * k, 6.5f, 5.5f);
            proto.Opened.Add("tavern");
            Shot2D(proto, outDir, "2_roof_off", 9f * k, 6.5f, 5.5f);
            Shot2D(proto, outDir, "4_close", 4.2f * k, 4f, 4.5f);
            proto.Opened.Add("canteen");
            Shot2D(proto, outDir, "5_wide", 13f * k, 13.5f, 7.5f);
        }

        static void Shot2D(InteriorProto2D proto, string outDir, string name, float zoom, float tileX, float tileY)
        {
            proto.Zoom = zoom;
            proto.LookAt(tileX, tileY);
            proto.ApplyCamera();
            proto.ApplyRoofs();
            Render(proto.Camera, Path.Combine(outDir, name + ".png"));
        }

        static void Render(Camera cam, string path)
        {
            const int width = 1600, height = 900;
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
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("[Proto] 스냅샷 " + Path.GetFullPath(path));
        }

        static void Shot(InteriorProto proto, string outDir, string name, int yawStep, float zoom, Vector3 target)
        {
            proto.YawStep = yawStep;
            proto.Zoom = zoom;
            proto.Target = target;
            proto.SnapCamera();
            proto.ApplyRoofs();
            Render(proto.Camera, Path.Combine(outDir, name + ".png"));
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
