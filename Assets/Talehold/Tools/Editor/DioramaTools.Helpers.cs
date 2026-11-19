using System.IO;
using Talehold.Proto.Diorama;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Talehold.Tools.Editor
{
    /// <summary>디오라마 장면 조립 도우미: 도형·모델 배치, 색상표 재질, 생성 텍스처(바닥·LUT).</summary>
    public static partial class DioramaTools
    {
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Transform Box(Transform parent, string name, Vector3 worldCenter, Vector3 size, Material mat)
        {
            var t = Prim(PrimitiveType.Cube, name, mat);
            t.SetParent(parent, false);
            t.position = worldCenter;
            t.localScale = size;
            return t;
        }

        static Transform LocalBox(Transform parent, string name, Vector3 localCenter, Vector3 size, Material mat)
            => LocalPrim(parent, PrimitiveType.Cube, name, localCenter, size, mat);

        /// <summary>부모 공간 위치·크기. 부모가 비균일 크기여도 보이는 크기가 size가 되도록 나눈다.</summary>
        static Transform LocalPrim(Transform parent, PrimitiveType type, string name, Vector3 localCenter, Vector3 size, Material mat)
        {
            var t = Prim(type, name, mat);
            t.SetParent(parent, false);
            t.localPosition = localCenter;
            t.localScale = size;
            return t;
        }

        /// <summary>
        /// 뼈에 부품을 붙인다. 위치·크기는 모델 원래 단위(뼈 기준, 캐릭터 정면 +z, 위 +y)로 주고,
        /// 바인드 자세에서 캐릭터 축으로 놓은 뒤 뼈의 자식으로 만든다(KayKit 뼈의 지역 축은 월드 축과 다르다).
        /// </summary>
        static Transform BonePrim(Transform bone, PrimitiveType type, string name, Vector3 offset, Vector3 size, Material mat)
        {
            var root = bone.root;
            var s = root.lossyScale;
            var t = Prim(type, name, mat);
            t.SetPositionAndRotation(bone.position + root.rotation * Vector3.Scale(offset, s), root.rotation);
            t.localScale = Vector3.Scale(size, s);
            t.SetParent(bone, true);
            return t;
        }

        static Transform Prim(PrimitiveType type, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            return go.transform;
        }

        /// <summary>KayKit 모델 하나를 놓는다. atlas = 그 팩의 색상표 재칠 아틀라스.</summary>
        static Transform Model(Transform parent, string rel, Vector3 pos, float yaw, float scale, string atlas)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{KayKit}/{rel}.fbx");
            if (src == null) { Debug.LogError("[Diorama] 모델 없음 " + rel); return Group(parent, "missing_" + rel); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = Vector3.one * scale;
            var m = Mat("atlas_" + atlas, "#ffffff", Tex($"{Recolored}/{atlas}_pal.png"));
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var arr = r.sharedMaterials;
                for (int i = 0; i < arr.Length; i++) arr[i] = m;
                r.sharedMaterials = arr;
            }
            return go.transform;
        }

        static Texture2D Tex(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogError("[Diorama] 텍스처 없음 " + path);
            return t;
        }

        /// <summary>URP Lit 재질(반사·반짝임 끔: 로우폴리 덩어리 + 부드러운 음영). 같은 이름이면 다시 쓴다.</summary>
        static Material Mat(string name, string hex, Texture2D tex = null, Vector2? tiling = null, bool transparent = false, float emission = 0f)
        {
            if (Mats.TryGetValue(name, out var cached)) return cached;
            string path = $"{GenDir}/Materials/{Safe(name)}.mat";
            EnsureFolder(GenDir + "/Materials");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = mat == null;
            if (fresh) mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ColorUtility.TryParseHtmlString(hex, out var c);
            mat.SetColor("_BaseColor", c);
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            mat.SetFloat("_Smoothness", 0.08f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_SpecularHighlights", 0f);
            mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (transparent)
            {
                mat.SetFloat("_Surface", 1);
                mat.SetFloat("_Blend", 0);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            if (emission > 0)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (fresh) AssetDatabase.CreateAsset(mat, path);
            else EditorUtility.SetDirty(mat);
            Mats[name] = mat;
            return mat;
        }

        static string Safe(string s) => s.Replace("#", "").Replace("/", "_");

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var f = Find(root.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        // ───────────── 생성 텍스처 (색상표 색만 쓴다) ─────────────

        static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2246822519);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }

        static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float xf = x - xi, yf = y - yi;
            float a = Hash(xi, yi, seed) / (float)uint.MaxValue, b = Hash(xi + 1, yi, seed) / (float)uint.MaxValue;
            float c = Hash(xi, yi + 1, seed) / (float)uint.MaxValue, d = Hash(xi + 1, yi + 1, seed) / (float)uint.MaxValue;
            float u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        /// <summary>풀·흙 바닥: 색상표 색 몇 개를 큰 얼룩 + 작은 점으로 섞은 이음매 없는 텍스처(그린 듯한 질감).</summary>
        static Texture2D GroundTexture(string name, string[] hexes, int seed)
        {
            string path = $"{GenDir}/{name}.png";
            const int n = 256;
            var cols = new Color[hexes.Length];
            for (int i = 0; i < hexes.Length; i++) ColorUtility.TryParseHtmlString(hexes[i], out cols[i]);
            var px = new Color[n * n];
            const float period = 8f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // 주기 경계에서 이어지게 네 귀퉁이를 섞는다
                    float fx = x / (float)n, fy = y / (float)n;
                    float Big(float ox, float oy) => ValueNoise((fx + ox) * period, (fy + oy) * period, seed);
                    float big = Mathf.Lerp(Mathf.Lerp(Big(0, 0), Big(-1, 0), fx), Mathf.Lerp(Big(0, -1), Big(-1, -1), fx), fy);
                    float small = Hash(x, y, seed + 7) / (float)uint.MaxValue;
                    float t = Mathf.Clamp01(0.5f + (big - 0.5f) * 0.9f) * (cols.Length - 1);
                    int i0 = Mathf.Clamp(Mathf.FloorToInt(t), 0, cols.Length - 2);
                    var c = Color.Lerp(cols[i0], cols[i0 + 1], Mathf.SmoothStep(0, 1, t - i0));
                    if (small > 0.97f) c = Color.Lerp(c, cols[(int)(small * 1000) % cols.Length], 0.4f);
                    c *= 0.96f + 0.04f * small;
                    c.a = 1;
                    px[y * n + x] = c;
                }
            return SaveTexture(path, n, n, px, true);
        }

        /// <summary>바닥 판자(나무) 또는 돌판(쇠색이면).</summary>
        static Texture2D FloorTexture(string name, string hex)
        {
            string path = $"{GenDir}/{name}.png";
            ColorUtility.TryParseHtmlString(hex, out var baseC);
            const int n = 64;
            var px = new Color[n * n];
            bool planks = baseC.r > baseC.b;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float v;
                    if (planks)
                    {
                        int row = y / 16;
                        bool seam = y % 16 == 0 || (x + row * 23) % 64 == 0;
                        v = seam ? 0.72f : 0.92f + 0.08f * (Hash(x / 8, row, 5) / (float)uint.MaxValue);
                    }
                    else
                    {
                        bool seam = y % 32 == 0 || (x + (y / 32) * 16) % 32 == 0;
                        v = seam ? 0.75f : 0.9f + 0.1f * (Hash(x / 16, y / 16, 9) / (float)uint.MaxValue);
                    }
                    var c = baseC * v;
                    c.a = 1;
                    px[y * n + x] = c;
                }
            return SaveTexture(path, n, n, px, true);
        }

        /// <summary>색 보정 LUT(32 크기, 1024×32 띠): 그림자는 푸르게, 밝은 곳은 호박색으로 살짝 기울인다(9.0.3).</summary>
        static Texture2D MakeLut()
        {
            string path = $"{GenDir}/diorama_lut.png";
            const int s = 32;
            var px = new Color[s * s * s];
            for (int b = 0; b < s; b++)
                for (int g = 0; g < s; g++)
                    for (int r = 0; r < s; r++)
                    {
                        var c = new Color(r / (s - 1f), g / (s - 1f), b / (s - 1f));
                        float l = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
                        var shadowTint = new Color(-0.02f, 0.0f, 0.04f);
                        var lightTint = new Color(0.04f, 0.015f, -0.03f);
                        c += shadowTint * (1 - l) * (1 - l) + lightTint * l * l;
                        // 살짝 S자 대비
                        c.r = Mathf.SmoothStep(0, 1, Mathf.Lerp(c.r, Mathf.SmoothStep(0, 1, c.r), 0.25f));
                        c.g = Mathf.SmoothStep(0, 1, Mathf.Lerp(c.g, Mathf.SmoothStep(0, 1, c.g), 0.25f));
                        c.b = Mathf.SmoothStep(0, 1, Mathf.Lerp(c.b, Mathf.SmoothStep(0, 1, c.b), 0.25f));
                        c.a = 1;
                        px[g * s * s + b * s + r] = c;
                    }
            var tex = SaveTexture(path, s * s, s, px, false);
            return tex;
        }

        static Texture2D SaveTexture(string path, int w, int h, Color[] px, bool srgbRepeat)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgbRepeat);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.sRGBTexture = srgbRepeat;
            imp.wrapMode = srgbRepeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled = srgbRepeat;
            imp.filterMode = FilterMode.Bilinear;
            if (!srgbRepeat) imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
