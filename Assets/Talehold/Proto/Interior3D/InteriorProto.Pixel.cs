using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Talehold.Proto
{
    /// <summary>도트 렌더 시험 설정 (09 9.9 실내 비교 시험 4단계). tavern.json의 "pixel".</summary>
    [Serializable]
    public class ProtoPixel
    {
        public float unitsPerTexel = 0.05f;   // 렌더 텍스처 한 칸 = 월드 0.05
        public int[] scales = { 2, 3, 4 };    // 화면 확대 배율 (정수배)
        public int defaultScale = 3;
        public string outline = "#1E1712";
        public float outlineWidth = 0.04f;
        public int spritePpu = 20;            // 도트 캐릭터: 그림 1칸 = 렌더 1칸
        public float spriteLift = 0.2f;       // 스프라이트 판을 카메라 쪽으로 (의자에 묻히지 않게)
        public float seatHeight = 0.3f;
        public string pants = "#4A3A2E";
        public float bloom = 0.7f, bloomThreshold = 0.9f, vignette = 0.25f;
        /// <summary>외부 도트 시트(프로젝트 기준 경로). 있으면 모든 도트 캐릭터가 이 시트를 쓴다. 줄: 앞·뒤·왼쪽·오른쪽, 칸: 대기·대기·걷기×4·앉기.</summary>
        public string sheet;
        public int cellW = 32, cellH = 48, sitCol = 6;
        /// <summary>원형 시트 폴더 (09 9.14): {castDir}/{id}/{id}_sheet.png, 줄 0 앞 3/4·줄 1 뒤 3/4, 왼쪽은 뒤집기.</summary>
        public string castDir = "Assets/Art/Characters";
        public bool useCast;
    }

    public sealed partial class InteriorProto
    {
        public enum CharacterStyle { Mesh, Sprite }

        [Header("도트 렌더 시험")]
        public bool PixelLook = true;
        public CharacterStyle Style = CharacterStyle.Sprite;
        public int PixelScale = 3;

        ProtoPixel Px => _l?.pixel ?? new ProtoPixel();
        bool _outline;
        Material _outlineMat;
        RenderTexture _playRt;
        RawImage _screen;
        Volume _volume;

        /// <summary>렌더 텍스처 세로 칸 수에 맞는 직교 크기 (한 칸 = unitsPerTexel).</summary>
        public float ZoomForTexels(int texH) => texH * Px.unitsPerTexel / 2f;

        void SetupPixel()
        {
            _outlineMat = null;
            var data = Camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = PixelLook;
            if (_volume == null)
            {
                _volume = gameObject.TryGetComponent<Volume>(out var v) ? v : gameObject.AddComponent<Volume>();
                _volume.isGlobal = true;
            }
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(Px.bloom);
            bloom.threshold.Override(Px.bloomThreshold);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(Px.vignette);
            _volume.sharedProfile = profile;
            _volume.enabled = PixelLook;
        }

        // ---------- 외곽선 (뒤집은 껍질) ----------

        Material OutlineMat()
        {
            if (_outlineMat != null) return _outlineMat;
            _outlineMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Proto Outline" };
            _outlineMat.SetColor("_BaseColor", Hex(Px.outline));
            _outlineMat.SetFloat("_Cull", (float)CullMode.Front);
            return _outlineMat;
        }

        void AddOutline(GameObject go)
        {
            if (!PixelLook || !_outline || go.name == "Eye") return;
            var o = new GameObject(go.name + " Outline");
            o.transform.SetParent(go.transform.parent, false);
            o.transform.localPosition = go.transform.localPosition;
            o.transform.localRotation = go.transform.localRotation;
            o.transform.localScale = go.transform.localScale + Vector3.one * (2f * Px.outlineWidth);
            o.AddComponent<MeshFilter>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            var r = o.AddComponent<MeshRenderer>();
            r.sharedMaterial = OutlineMat();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- 카메라: 칸에 맞추기, 화면 확대 ----------

        void AfterCamera()
        {
            if (PixelLook)
            {
                // 카메라를 렌더 칸 단위로 맞춰 움직일 때 도트가 떨리지 않게
                float t = Px.unitsPerTexel;
                var tr = Camera.transform;
                var local = Quaternion.Inverse(tr.rotation) * tr.position;
                local.x = Mathf.Round(local.x / t) * t;
                local.y = Mathf.Round(local.y / t) * t;
                tr.position = tr.rotation * local;
                if (Application.isPlaying) PlayScreen();
            }
            UpdateBillboards();
        }

        /// <summary>Play: 낮은 해상도 렌더 텍스처를 화면에 정수배로 띄운다.</summary>
        void PlayScreen()
        {
            int scale = Mathf.Max(1, PixelScale);
            int w = Mathf.Max(1, Screen.width / scale), h = Mathf.Max(1, Screen.height / scale);
            Camera.orthographicSize = ZoomForTexels(h);
            if (_playRt == null || _playRt.width != w || _playRt.height != h)
            {
                if (_playRt != null) { Camera.targetTexture = null; _playRt.Release(); }
                _playRt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Point };
                Camera.targetTexture = _playRt;
            }
            if (_screen == null)
            {
                var canvas = new GameObject("Pixel Screen").AddComponent<Canvas>();
                canvas.transform.SetParent(transform, false);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = -100;
                _screen = new GameObject("Image").AddComponent<RawImage>();
                _screen.transform.SetParent(canvas.transform, false);
                var rt = _screen.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
            }
            _screen.gameObject.SetActive(true);
            _screen.texture = _playRt;
            _screen.rectTransform.sizeDelta = new Vector2(w * scale, h * scale);
        }

        int NextScale(int dir)
        {
            var list = Px.scales;
            int i = Array.IndexOf(list, PixelScale);
            if (i < 0) i = Array.IndexOf(list, Px.defaultScale);
            return list[Mathf.Clamp(i + dir, 0, list.Length - 1)];
        }

        /// <summary>도트 렌더를 끌 때 화면 텍스처를 떼고 숨긴다.</summary>
        void SetPixelOff()
        {
            if (PixelLook) return;
            if (Camera != null) Camera.targetTexture = null;
            if (_screen != null) _screen.gameObject.SetActive(false);
        }

        // ---------- A안: 도트 스프라이트 캐릭터 ----------

        sealed class SpriteRig
        {
            public Transform Quad;
            public Material Mat;
            public Texture2D Front, Back, SitFront, SitBack;
            public Texture2D Left, Right, SitLeft, SitRight; // 외부 시트에만
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> _sheets = new System.Collections.Generic.Dictionary<string, Texture2D>();

        Texture2D SheetCell(int row, int col) => SheetCell(Px.sheet, row, col);

        /// <summary>시트(프로젝트 기준 경로)의 (줄, 칸) 한 칸. 시트 줄 0이 맨 위.</summary>
        Texture2D SheetCell(string path, int row, int col)
        {
            var px = Px;
            if (!_sheets.TryGetValue(path, out var sheet) || sheet == null)
            {
                sheet = new Texture2D(2, 2);
                sheet.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.dataPath, "..", path)));
                _sheets[path] = sheet;
            }
            int rows = sheet.height / px.cellH;
            var cell = new Texture2D(px.cellW, px.cellH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            cell.SetPixels(sheet.GetPixels(col * px.cellW, (rows - 1 - row) * px.cellH, px.cellW, px.cellH));
            cell.Apply();
            return cell;
        }

        void MakeSprite(Person p)
        {
            var d = p.Def;
            Color body = Hex(d.body), skin = Hex(d.skin), hair = Hex(d.hair), pants = Hex(Px.pants);
            SpriteRig rig;
            if (Px.useCast && !string.IsNullOrEmpty(d.archetype))
            {
                // 원형 시트 (09 9.14): 앞·뒤 3/4 두 줄, 왼쪽은 뒤집기
                string path = Px.castDir + "/" + d.archetype + "/" + d.archetype + "_sheet.png";
                rig = new SpriteRig
                {
                    Front = SheetCell(path, 0, 0), Back = SheetCell(path, 1, 0),
                    SitFront = SheetCell(path, 0, Px.sitCol), SitBack = SheetCell(path, 1, Px.sitCol),
                };
            }
            else if (!string.IsNullOrEmpty(Px.sheet))
            {
                int sit = Px.sitCol;
                rig = new SpriteRig
                {
                    Front = SheetCell(0, 0), Back = SheetCell(1, 0), Left = SheetCell(2, 0), Right = SheetCell(3, 0),
                    SitFront = SheetCell(0, sit), SitBack = SheetCell(1, sit), SitLeft = SheetCell(2, sit), SitRight = SheetCell(3, sit),
                };
            }
            else rig = new SpriteRig
            {
                Front = Chibi(true, false, body, skin, hair, pants),
                Back = Chibi(false, false, body, skin, hair, pants),
                SitFront = Chibi(true, true, body, skin, hair, pants),
                SitBack = Chibi(false, true, body, skin, hair, pants),
            };
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Sprite";
            Kill(quad.GetComponent<Collider>());
            quad.transform.SetParent(p.Root, false);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            rig.Mat = new Material(shader) { name = "Proto Sprite " + d.name };
            rig.Mat.SetColor("_BaseColor", Color.white);
            rig.Mat.SetFloat("_Smoothness", 0f);
            rig.Mat.SetFloat("_AlphaClip", 1f);
            rig.Mat.SetFloat("_Cutoff", 0.5f);
            rig.Mat.EnableKeyword("_ALPHATEST_ON");
            rig.Mat.SetFloat("_Cull", (float)CullMode.Off);
            quad.GetComponent<MeshRenderer>().sharedMaterial = rig.Mat;
            rig.Quad = quad.transform;
            p.Sprite = rig;
        }

        void UpdateBillboards()
        {
            if (Camera == null) return;
            var camFwd = Camera.transform.forward;
            camFwd.y = 0f;
            camFwd.Normalize();
            var toCam = -camFwd;
            var camRight = Vector3.Cross(Vector3.up, camFwd);
            float yaw = Camera.transform.eulerAngles.y;
            float ppu = Px.spritePpu;
            const float cos30 = 0.8660254f;
            foreach (var p in _people)
            {
                var rig = p.Sprite;
                if (rig == null) continue;
                var f = p.Root.forward;
                float fd = Vector3.Dot(f, toCam), rd = Vector3.Dot(f, camRight);
                bool front = fd > -0.01f;
                bool right = rd >= 0f;
                Texture2D tex;
                if (rig.Left != null)
                {
                    // 외부 시트: 네 방향 그림을 그대로 (뒤집지 않는다)
                    bool side = Mathf.Abs(rd) > Mathf.Abs(fd) + 0.01f;
                    tex = p.Sitting
                        ? (side ? (right ? rig.SitRight : rig.SitLeft) : (front ? rig.SitFront : rig.SitBack))
                        : (side ? (right ? rig.Right : rig.Left) : (front ? rig.Front : rig.Back));
                    right = true;
                }
                else tex = p.Sitting ? (front ? rig.SitFront : rig.SitBack) : (front ? rig.Front : rig.Back);
                rig.Mat.SetTexture("_BaseMap", tex);
                rig.Mat.SetTextureScale("_BaseMap", new Vector2(right ? 1f : -1f, 1f));
                rig.Mat.SetTextureOffset("_BaseMap", new Vector2(right ? 0f : 1f, 0f));
                float w = tex.width / ppu, h = tex.height / ppu / cos30; // 세운 판: 30° 내려다볼 때 줄어드는 만큼 키운다
                rig.Quad.rotation = Quaternion.Euler(0f, yaw, 0f);
                rig.Quad.localScale = new Vector3(w, h, 1f);
                float lift = p.Sitting ? Px.seatHeight : 0f;
                rig.Quad.position = new Vector3(p.Root.position.x, 0f, p.Root.position.z) + toCam * Px.spriteLift + Vector3.up * (lift + h / 2f);
            }
        }

        /// <summary>
        /// 16×25 도트 2등신 (오른쪽 3/4 앞모습 또는 뒷모습, 서기·앉기). 외곽선은 칠한 칸 둘레에 자동으로.
        /// 시험용 임시 그림이다(실제 그림은 PixelLab·VARCO·Aseprite).
        /// </summary>
        static Texture2D Chibi(bool front, bool sit, Color body, Color skin, Color hair, Color pants)
        {
            const int W = 16, H = 25;
            var px = new Color[W * H];
            void Set(int x, int y, Color c) { if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = c; }
            Color Dark(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);
            int drop = sit ? 3 : 0; // 앉으면 윗몸이 내려온다

            // 다리
            if (!sit)
            {
                for (int y = 0; y <= 3; y++)
                    foreach (int x in new[] { 5, 6, 9, 10 }) Set(x, y, y == 0 ? Dark(pants, 0.6f) : pants);
            }
            else if (front)
            {
                for (int x = 5; x <= 12; x++) { Set(x, 1, pants); Set(x, 2, Dark(pants, 0.85f)); }
                Set(12, 0, Dark(pants, 0.6f)); Set(11, 0, Dark(pants, 0.6f)); // 앞으로 내민 발
            }
            else for (int x = 5; x <= 10; x++) { Set(x, 1, pants); Set(x, 2, pants); }

            // 몸통과 팔
            for (int y = 4 - drop; y <= 11 - drop; y++)
                for (int x = 4; x <= 11; x++) Set(x, y, x >= 10 ? Dark(body, 0.82f) : body);
            for (int y = 5 - drop; y <= 10 - drop; y++) { Set(3, y, Dark(body, 0.88f)); Set(12, y, Dark(body, 0.72f)); }
            Set(3, 5 - drop, skin); Set(12, 5 - drop, Dark(skin, 0.85f)); // 손

            // 머리
            float cx = 8f, cy = 18f - drop, r = 5.6f;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    if (dx * dx + dy * dy > r * r) continue;
                    bool isHair = front
                        ? (y >= cy + 1 || (x <= 4 && y >= cy - 4) || (y == (int)cy && x <= 7))
                        : y >= cy - 4;
                    var c = isHair ? (x >= 10 ? Dark(hair, 0.8f) : hair) : (x >= 11 ? Dark(skin, 0.88f) : skin);
                    Set(x, y, c);
                }
            if (front)
            {
                int ey = (int)cy - 2;
                var eye = new Color(0.1f, 0.08f, 0.06f, 1f);
                Set(9, ey, eye); Set(9, ey + 1, eye); Set(12, ey, eye); Set(12, ey + 1, eye);
                Set(10, ey - 2, Dark(skin, 0.75f)); Set(11, ey - 2, Dark(skin, 0.75f)); // 입
            }

            // 외곽선
            var outline = new Color(0.12f, 0.09f, 0.07f, 1f);
            var copy = (Color[])px.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (copy[y * W + x].a > 0f) continue;
                    bool edge = (x > 0 && copy[y * W + x - 1].a > 0f) || (x < W - 1 && copy[y * W + x + 1].a > 0f)
                             || (y > 0 && copy[(y - 1) * W + x].a > 0f) || (y < H - 1 && copy[(y + 1) * W + x].a > 0f);
                    if (edge) px[y * W + x] = outline;
                }

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
