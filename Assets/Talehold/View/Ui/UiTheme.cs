using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// HUD 테마 (07 7.3 구현 규칙 W6 UI 2차): 양피지 판·금색 강조·짙은 갈색 글자. 스프라이트는 코드로 만든다(아트 에셋 전까지).
    /// </summary>
    public static class UiTheme
    {
        // ---------- 색 ----------
        // 기본은 양피지(Main). 장면이 Use()로 다른 팔레트를 입힐 수 있다(Main3D: 09 9.0.12 등불 유리).
        static Color _parchment, _parchmentDark, _border, _borderLight, _gold, _goldLight, _ink, _inkMuted,
            _good, _bad, _alert, _urgent, _heart, _headerBand, _shadow, _navy, _navyLight, _barInk;
        static UiTheme() => ResetPalette();

        public static Color Parchment => _parchment;
        public static Color ParchmentDark => _parchmentDark;
        public static Color Border => _border;
        public static Color BorderLight => _borderLight;
        public static Color Gold => _gold;
        public static Color GoldLight => _goldLight;
        public static Color Ink => _ink;
        public static Color InkMuted => _inkMuted;
        public static Color Good => _good;
        public static Color Bad => _bad;
        public static Color Alert => _alert;
        /// <summary>다급한 알림 바탕(웨이브 임박 등).</summary>
        public static Color Urgent => _urgent;
        public static Color Heart => _heart;
        public static Color HeaderBand => _headerBand;
        public static Color Shadow => _shadow;
        /// <summary>장원 양식: 상단 띠·메달 바탕(짙은 남색).</summary>
        public static Color Navy => _navy;
        public static Color NavyLight => _navyLight;
        /// <summary>상단 띠 위 글자색(양피지 양식에선 Ink).</summary>
        public static Color BarInk => _barInk;

        /// <summary>
        /// HUD 양식. Parchment = 양피지 둥근 판(Main). Estate = 장원 양식(Main3D, 09 9.0.12):
        /// 상아색 종이 판 + 놋쇠 겹줄 테두리 + 남색 상단 띠·메달 아이콘, 제목은 명조.
        /// </summary>
        public enum HudStyle { Parchment, Estate }
        public static HudStyle Style { get; private set; }
        public static bool Estate => Style == HudStyle.Estate;

        /// <summary>양피지 기본 팔레트로 되돌린다.</summary>
        public static void ResetPalette()
        {
            _parchment = Hex("F4EAD2"); _parchmentDark = Hex("E6D7B4");
            _border = Hex("6B4F33"); _borderLight = Hex("A88A5F");
            _gold = Hex("C99A3B"); _goldLight = Hex("F2D48A");
            _ink = Hex("3A2B1E"); _inkMuted = Hex("7D6A55");
            _good = Hex("4E8A3E"); _bad = Hex("B6413A"); _alert = Hex("D9473F");
            _urgent = new Color(0.95f, 0.72f, 0.66f);
            _heart = Hex("D95C7A"); _headerBand = Hex("D9C597");
            _shadow = new Color(0f, 0f, 0f, 0.25f);
            _navy = Hex("6B4F33"); _navyLight = Hex("A88A5F"); _barInk = _ink;
            Style = HudStyle.Parchment;
            _titleFonts = null; _titleFont = null;
            ClearCaches();
        }

        /// <summary>
        /// 팔레트를 덮어쓴다: (이름, "RRGGBB" 또는 "RRGGBBAA"). 이름은 위 색 속성 이름. 없는 이름은 무시하고, 빠진 색은 기본 그대로.
        /// 판 스프라이트·IMGUI 스킨은 색이 구워져 있으므로 다시 만든다. HUD를 짓기 전에 부른다.
        /// </summary>
        public static void Use(System.Collections.Generic.IEnumerable<(string name, string hex)> colors, HudStyle style = HudStyle.Parchment, string[] titleFonts = null)
        {
            ResetPalette();
            Style = style;
            _titleFonts = titleFonts != null && titleFonts.Length > 0 ? titleFonts : null;
            var set = new System.Collections.Generic.Dictionary<string, System.Action<Color>>
            {
                ["Parchment"] = c => _parchment = c, ["ParchmentDark"] = c => _parchmentDark = c,
                ["Border"] = c => _border = c, ["BorderLight"] = c => _borderLight = c,
                ["Gold"] = c => _gold = c, ["GoldLight"] = c => _goldLight = c,
                ["Ink"] = c => _ink = c, ["InkMuted"] = c => _inkMuted = c,
                ["Good"] = c => _good = c, ["Bad"] = c => _bad = c, ["Alert"] = c => _alert = c, ["Urgent"] = c => _urgent = c,
                ["Heart"] = c => _heart = c, ["HeaderBand"] = c => _headerBand = c, ["Shadow"] = c => _shadow = c,
                ["Navy"] = c => _navy = c, ["NavyLight"] = c => _navyLight = c, ["BarInk"] = c => _barInk = c,
            };
            foreach (var (name, hex) in colors)
                if (name != null && set.TryGetValue(name, out var apply) && ColorUtility.TryParseHtmlString("#" + hex, out var c)) apply(c);
            ClearCaches();
        }

        static void ClearCaches()
        {
            _panel = null; _skin = null; _band = null; _medal = null; _rule = null; _ring = null; _button = null;
        }

        /// <summary>아이콘 원 색: 종류 → 색.</summary>
        public static readonly Color IconFood = Hex("7FA650");
        public static readonly Color IconMaterial = Hex("9A6B3F");
        public static readonly Color IconSilver = Hex("C99A3B");
        public static readonly Color IconPeople = Hex("5B7DB1");
        public static readonly Color IconMood = Hex("D08A3C");
        public static readonly Color IconWave = Hex("A8443C");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }

        // ---------- 스프라이트 ----------
        static Sprite _panel, _panelPlain, _pill, _circle, _bar, _worldPlate, _band, _medal, _rule, _ring, _button;

        /// <summary>맵 위 이름표·말풍선용 둥근 판 (월드 단위가 작아 PPU를 크게, 9분할).</summary>
        public static Sprite WorldPlate => _worldPlate != null ? _worldPlate : _worldPlate = Rounded(64, 14, 0, Color.white, Color.white, 320f);

        /// <summary>둥근 판 (9분할, 테두리 3px).</summary>
        public static Sprite Panel => _panel != null ? _panel : _panel = Estate ? Ornate(96) : Rounded(64, 14, 3, Parchment, Border);
        /// <summary>장원 양식 상단 띠: 남색 결 + 아래 놋쇠 겹줄(9분할, 가로로 늘린다).</summary>
        public static Sprite Band => _band != null ? _band : _band = BandSprite();
        /// <summary>장원 양식 메달: 남색 원 + 놋쇠 고리 + 안쪽 실선(색은 굽혀 있다 → Image.color는 흰색).</summary>
        public static Sprite Medal => _medal != null ? _medal : _medal = MedalSprite(96);
        /// <summary>제목 아래 놋쇠 실선(왼쪽이 진하고 오른쪽으로 흐려진다).</summary>
        public static Sprite Rule => _rule != null ? _rule : _rule = RuleSprite();
        /// <summary>메달의 놋쇠 고리만(가운데 투명): 색 원 아이콘 위에 얹는다.</summary>
        public static Sprite Ring => _ring != null ? _ring : _ring = MedalSprite(96, true);
        /// <summary>아이콘 원 색: 장원 양식은 남색 쪽으로 가라앉힌 보석색.</summary>
        public static Color IconTint(Color c) => Estate ? Color.Lerp(c, Navy, 0.45f) : c;
        /// <summary>테두리 없는 둥근 판(색은 Image.color로).</summary>
        public static Sprite PanelPlain => _panelPlain != null ? _panelPlain : _panelPlain = Rounded(64, 12, 0, Color.white, Color.white);
        /// <summary>버튼 바탕. 장원 양식은 작은 버튼에도 맞게 가는 놋쇠 테(판 장식은 버튼엔 크다).</summary>
        public static Sprite ButtonFace => !Estate ? Panel : _button != null ? _button : _button = Rounded(48, 5, 2, Color.white, Color.Lerp(BorderLight, Border, 0.35f));
        public static Sprite Pill => _pill != null ? _pill : _pill = Rounded(48, 23, 0, Color.white, Color.white);
        public static Sprite Circle => _circle != null ? _circle : _circle = Rounded(64, 31, 0, Color.white, Color.white);
        public static Sprite Bar => _bar != null ? _bar : _bar = Rounded(32, 6, 0, Color.white, Color.white);

        /// <summary>반지름 radius, 테두리 border인 둥근 사각형. 9분할 테두리는 radius+1.</summary>
        static Sprite Rounded(int size, int radius, int border, Color fill, Color edge, float ppu = 100f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = DistanceOutside(x + 0.5f, y + 0.5f, size, radius); // 둥근 사각형 밖으로의 거리(안은 음수)
                    float alpha = Mathf.Clamp01(0.5f - d);
                    var c = border > 0 && d > -border ? edge : fill;
                    c.a *= alpha;
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            float b = radius + 1;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        static float DistanceOutside(float x, float y, int size, int radius)
        {
            float cx = Mathf.Clamp(x, radius, size - radius);
            float cy = Mathf.Clamp(y, radius, size - radius);
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - radius;
        }

        public static Font Font => WhiteboxSprites.Font;

        static string[] _titleFonts;
        static Font _titleFont;
        /// <summary>제목·이름·수치 글꼴. 장원 양식은 명조(view3d.json uiTitleFonts: 번들 글꼴 이름 먼저, 그다음 OS 글꼴), 아니면 본문과 같다.</summary>
        public static Font TitleFont => _titleFonts == null ? Font : _titleFont != null ? _titleFont : _titleFont = WhiteboxSprites.LoadFont(_titleFonts);

        // ---------- 장원 양식 스프라이트 (코드로 굽는다) ----------

        /// <summary>결정적 잡음(0~1): 종이 결. 같은 좌표면 같은 값.</summary>
        static float Grain(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 1023) / 1023f;
        }

        /// <summary>
        /// 상아색 종이 판: 바깥 짙은 갈색 1px, 2px 띄워 놋쇠 2px, 다시 띄워 놋쇠 실선. 네 귀퉁이에 놋쇠 마름모.
        /// 9분할 테두리 = 16px (귀퉁이 장식까지).
        /// </summary>
        static Sprite Ornate(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            var outer = Border; var brass = BorderLight; var brassHi = Color.Lerp(BorderLight, GoldLight, 0.5f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cx = Mathf.Min(x, size - 1 - x), cy = Mathf.Min(y, size - 1 - y);
                    int e = Mathf.Min(cx, cy); // 가장자리까지 픽셀
                    if (cx + cy < 2) { px[y * size + x] = Color.clear; continue; } // 귀퉁이를 깎는다
                    float g = Grain(x, y) * 0.035f - 0.0175f;
                    float vignette = Mathf.Clamp01(1f - e / 14f) * 0.05f; // 가장자리로 갈수록 조금 진하게
                    var c = new Color(Parchment.r + g - vignette, Parchment.g + g - vignette, Parchment.b + g - vignette * 1.3f, Parchment.a);
                    if (e == 0) c = outer;
                    else if (e == 3) c = brassHi;
                    else if (e == 4) c = brass;
                    else if (e == 6) c = Color.Lerp(c, brass, 0.7f);
                    float dx = Mathf.Abs(cx - 6.5f), dy = Mathf.Abs(cy - 6.5f); // 귀퉁이 마름모
                    if (dx + dy <= 3.2f) c = dx + dy <= 1.6f ? brassHi : brass;
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            const float b = 16;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        static Sprite BandSprite()
        {
            const int w = 32, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float t = y / (float)(h - 1); // 0 아래 → 1 위
                    var c = Color.Lerp(Navy, NavyLight, t * 0.55f);
                    float g = Grain(x, y) * 0.03f - 0.015f;
                    c = new Color(c.r + g, c.g + g, c.b + g, 0.97f);
                    if (y <= 1) c = BorderLight;                              // 아래 놋쇠 2px
                    else if (y == 2) c = new Color(0, 0, 0, 0.55f);
                    else if (y == 4) c = Color.Lerp(c, BorderLight, 0.45f);   // 안쪽 가는 줄
                    else if (y == h - 1) c = Color.Lerp(c, Color.black, 0.4f);
                    px[y * w + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(4, 8, 4, 8));
        }

        static Sprite MedalSprite(int size, bool ringOnly = false)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            float r = size * 0.5f, k = size / 96f;
            var brassHi = Color.Lerp(BorderLight, GoldLight, 0.55f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float edge = r - Mathf.Sqrt(dx * dx + dy * dy); // 바깥에서 안쪽으로의 거리
                    if (edge < 0) { px[y * size + x] = Color.clear; continue; }
                    Color c;
                    if (edge < 1.5f * k) c = Border;
                    else if (edge < 6f * k) c = Color.Lerp(BorderLight, brassHi, Mathf.Clamp01(dy / r * 0.5f + 0.5f)); // 위가 밝은 놋쇠 고리
                    else if (edge < 7.5f * k) c = Border;
                    else if (ringOnly) c = Color.clear;
                    else
                    {
                        c = Color.Lerp(Navy, NavyLight, Mathf.Clamp01(dy / r * 0.5f + 0.5f));
                        if (Mathf.Abs(edge - 10f * k) < 0.7f * k) c = Color.Lerp(c, BorderLight, 0.6f); // 안쪽 실선
                    }
                    c.a *= Mathf.Clamp01(edge * 1.5f);
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite RuleSprite()
        {
            const int w = 128, h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = y == 1 || y == 2 ? BorderLight : Color.clear;
                    c.a *= Mathf.SmoothStep(0f, 1f, 1f - x / (float)w);
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0, 0.5f), 100f);
        }


        // ---------- IMGUI 스킨 (결정 창·정보창·직무 보드 등 아직 IMGUI인 창) ----------
        static GUISkin _skin;
        static Texture2D _boxTex, _buttonTex, _buttonHover, _buttonActive;

        /// <summary>IMGUI 창에 같은 색을 입힌다. OnGUI 맨 앞에서 부른다.</summary>
        public static void ApplyImgui()
        {
            if (_skin == null)
            {
                _skin = Object.Instantiate(GUI.skin);
                _boxTex = Estate ? Panel.texture : Flat(Parchment, Border);
                _buttonTex = Flat(ParchmentDark, BorderLight);
                _buttonHover = Flat(GoldLight, Gold);
                _buttonActive = Flat(Gold, Border);
                foreach (var st in new[] { _skin.box, _skin.window })
                {
                    st.normal.background = _boxTex;
                    st.normal.textColor = Ink;
                    st.border = Estate ? new RectOffset(16, 16, 16, 16) : new RectOffset(3, 3, 3, 3);
                }
                _skin.button.normal.background = _buttonTex;
                _skin.button.hover.background = _buttonHover;
                _skin.button.active.background = _buttonActive;
                _skin.button.focused.background = _buttonTex;
                _skin.button.onNormal.background = _buttonActive;
                foreach (var st in new[] { _skin.button.normal, _skin.button.hover, _skin.button.active, _skin.button.focused, _skin.button.onNormal })
                    st.textColor = Ink;
                _skin.button.border = new RectOffset(3, 3, 3, 3);
                _skin.label.normal.textColor = Ink;
                _skin.font = Font;
            }
            GUI.skin = _skin;
        }

        static Texture2D Flat(Color fill, Color edge)
        {
            const int s = 8;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    tex.SetPixel(x, y, x < 2 || y < 2 || x >= s - 2 || y >= s - 2 ? edge : fill);
            tex.Apply();
            return tex;
        }
    }
}
