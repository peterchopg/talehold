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
            _good, _bad, _alert, _urgent, _heart, _headerBand, _shadow;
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
            ClearCaches();
        }

        /// <summary>
        /// 팔레트를 덮어쓴다: (이름, "RRGGBB" 또는 "RRGGBBAA"). 이름은 위 색 속성 이름. 없는 이름은 무시하고, 빠진 색은 기본 그대로.
        /// 판 스프라이트·IMGUI 스킨은 색이 구워져 있으므로 다시 만든다. HUD를 짓기 전에 부른다.
        /// </summary>
        public static void Use(System.Collections.Generic.IEnumerable<(string name, string hex)> colors)
        {
            ResetPalette();
            var set = new System.Collections.Generic.Dictionary<string, System.Action<Color>>
            {
                ["Parchment"] = c => _parchment = c, ["ParchmentDark"] = c => _parchmentDark = c,
                ["Border"] = c => _border = c, ["BorderLight"] = c => _borderLight = c,
                ["Gold"] = c => _gold = c, ["GoldLight"] = c => _goldLight = c,
                ["Ink"] = c => _ink = c, ["InkMuted"] = c => _inkMuted = c,
                ["Good"] = c => _good = c, ["Bad"] = c => _bad = c, ["Alert"] = c => _alert = c, ["Urgent"] = c => _urgent = c,
                ["Heart"] = c => _heart = c, ["HeaderBand"] = c => _headerBand = c, ["Shadow"] = c => _shadow = c,
            };
            foreach (var (name, hex) in colors)
                if (name != null && set.TryGetValue(name, out var apply) && ColorUtility.TryParseHtmlString("#" + hex, out var c)) apply(c);
            ClearCaches();
        }

        static void ClearCaches()
        {
            _panel = null; _skin = null;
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
        static Sprite _panel, _panelPlain, _pill, _circle, _bar, _worldPlate;

        /// <summary>맵 위 이름표·말풍선용 둥근 판 (월드 단위가 작아 PPU를 크게, 9분할).</summary>
        public static Sprite WorldPlate => _worldPlate != null ? _worldPlate : _worldPlate = Rounded(64, 14, 0, Color.white, Color.white, 320f);

        /// <summary>둥근 판 (9분할, 테두리 3px).</summary>
        public static Sprite Panel => _panel != null ? _panel : _panel = Rounded(64, 14, 3, Parchment, Border);
        /// <summary>테두리 없는 둥근 판(색은 Image.color로).</summary>
        public static Sprite PanelPlain => _panelPlain != null ? _panelPlain : _panelPlain = Rounded(64, 12, 0, Color.white, Color.white);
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

        // ---------- IMGUI 스킨 (결정 창·정보창·직무 보드 등 아직 IMGUI인 창) ----------
        static GUISkin _skin;
        static Texture2D _boxTex, _buttonTex, _buttonHover, _buttonActive;

        /// <summary>IMGUI 창에 같은 색을 입힌다. OnGUI 맨 앞에서 부른다.</summary>
        public static void ApplyImgui()
        {
            if (_skin == null)
            {
                _skin = Object.Instantiate(GUI.skin);
                _boxTex = Flat(Parchment, Border);
                _buttonTex = Flat(ParchmentDark, BorderLight);
                _buttonHover = Flat(GoldLight, Gold);
                _buttonActive = Flat(Gold, Border);
                foreach (var st in new[] { _skin.box, _skin.window })
                {
                    st.normal.background = _boxTex;
                    st.normal.textColor = Ink;
                    st.border = new RectOffset(3, 3, 3, 3);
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
