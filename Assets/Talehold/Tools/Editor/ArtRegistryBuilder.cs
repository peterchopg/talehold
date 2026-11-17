using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Art;
using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 아트 파이프라인 (09 9.5·9.7): Assets/Art의 그림을 규격대로 임포트하고, 파일 이름으로 ArtRegistry를 다시 만든다.
    /// 메뉴 Talehold/Art/Rebuild Registry, 그리고 Assets/Art가 바뀔 때마다 자동.
    /// </summary>
    public sealed class ArtRegistryBuilder : AssetPostprocessor
    {
        const string RegistryPath = "Assets/Resources/" + ArtRegistry.ResourceName + ".asset";
        const int PixelsPerUnit = 128; // 9.5 화면 기준

        void OnPreprocessTexture()
        {
            var key = ArtNames.Parse(assetPath);
            if (!key.HasValue) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            var feet = key.Value.Kind == ArtKind.Character || key.Value.Kind == ArtKind.Enemy || key.Value.Kind == ArtKind.Building || key.Value.Kind == ArtKind.Prop;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)(feet ? SpriteAlignment.BottomCenter : SpriteAlignment.Center); // 피벗 (9.5)
            importer.SetTextureSettings(settings);
            importer.textureCompression = key.Value.Kind == ArtKind.Building
                ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            if (key.Value.Kind == ArtKind.Character && (key.Value.Variant != "front" && key.Value.Variant != "back"))
            {
                // 도트 시트 (09 9.17 2단계): 점 필터, 밉맵 없음 (칸을 UV로 고른다)
                importer.filterMode = FilterMode.Point;
                importer.isReadable = !key.Value.Variant.EndsWith("raw", System.StringComparison.Ordinal); // 재생 시트의 빈 칸만 읽는다
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
            }
            if (key.Value.Kind == ArtKind.Tile)
            {
                // 도트 타일 (09 9.16·9.17): 점 필터, 밉맵, 반복, 압축 없음
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
            }
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.StartsWith(ArtNames.Root, System.StringComparison.Ordinal)))
                EditorApplication.delayCall += () => Rebuild(false);
        }

        /// <summary>Assets/Art를 임포트 설정째 다시 들이고 등록부를 다시 만든다(임포트 규칙을 바꾼 뒤). 배치모드에서도 부를 수 있다.</summary>
        [MenuItem("Talehold/Art/Reimport Art")]
        public static void ReimportArt()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art" }))
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            Rebuild(true);
        }

        [MenuItem("Talehold/Art/Rebuild Registry")]
        public static void RebuildMenu() => Rebuild(true);

        public static void Rebuild(bool report)
        {
            var entries = new List<ArtRegistry.Entry>();
            var unmatched = new List<string>();
            if (AssetDatabase.IsValidFolder("Assets/Art"))
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { "Assets/Art" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var key = ArtNames.Parse(path);
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (!key.HasValue || sprite == null) { unmatched.Add(path); continue; }
                    entries.Add(new ArtRegistry.Entry { Kind = key.Value.Kind, Id = key.Value.Id, Variant = key.Value.Variant, Sprite = sprite });
                }
            }
            entries = entries.GroupBy(e => (e.Kind, e.Id, e.Variant)).Select(g => g.First())
                .OrderBy(e => e.Kind).ThenBy(e => e.Id, System.StringComparer.Ordinal).ThenBy(e => e.Variant, System.StringComparer.Ordinal).ToList();

            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            var registry = AssetDatabase.LoadAssetAtPath<ArtRegistry>(RegistryPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<ArtRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryPath);
            }
            registry.SetEntries(entries);
            registry.SetModels(PropModels());
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            ArtRegistry.Current = registry;

            var unknown = UnknownIds(entries);
            foreach (var p in unmatched) Debug.LogWarning($"[Art] 9.7 이름 규칙에 맞지 않음: {p}");
            foreach (var u in unknown) Debug.LogWarning($"[Art] 데이터에 없는 ID: {u}");
            if (report) Debug.Log($"[Art] 레지스트리 {entries.Count}개 (규칙 밖 {unmatched.Count}, 모르는 ID {unknown.Count})");
        }

        /// <summary>3D 가구 모델 (09 9.15): Props3D/{id}/{id}.fbx(축 변환을 구운 것)와 Textures/의 첫 색 텍스처.</summary>
        static List<ArtRegistry.ModelEntry> PropModels()
        {
            const string dir = "Assets/Art/Props3D";
            var list = new List<ArtRegistry.ModelEntry>();
            if (!AssetDatabase.IsValidFolder(dir)) return list;
            foreach (var sub in AssetDatabase.GetSubFolders(dir).OrderBy(d => d, System.StringComparer.Ordinal))
            {
                string id = System.IO.Path.GetFileName(sub);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(sub + "/" + id + ".fbx");
                if (prefab == null) continue;
                Texture2D tex = null;
                if (AssetDatabase.IsValidFolder(sub + "/Textures"))
                    tex = AssetDatabase.FindAssets("t:Texture2D", new[] { sub + "/Textures" })
                        .Select(g => AssetDatabase.GUIDToAssetPath(g)).OrderBy(p => p, System.StringComparer.Ordinal)
                        .Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>(p))
                        .FirstOrDefault(t => t != null && !t.name.Contains("normal"));
                list.Add(new ArtRegistry.ModelEntry { Id = id, Prefab = prefab, Texture = tex });
            }
            return list;
        }

        /// <summary>캐릭터·적·초상화의 ID가 데이터(원형·적·부관)에 있는지.</summary>
        static List<string> UnknownIds(IEnumerable<ArtRegistry.Entry> entries)
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid) return new List<string>();
            var archetypes = new HashSet<string>(result.Data.Archetypes.Select(a => a.Id)) { "adjutant" };
            var enemies = new HashSet<string>(result.Data.Enemies.Select(e => e.Id));
            return entries.Where(e => (e.Kind == ArtKind.Character || e.Kind == ArtKind.Portrait) && !archetypes.Contains(e.Id)
                                      || e.Kind == ArtKind.Enemy && !enemies.Contains(e.Id))
                .Select(e => new ArtKey(e.Kind, e.Id, e.Variant).ToString()).ToList();
        }
    }
}
