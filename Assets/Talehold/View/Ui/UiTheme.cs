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
        public static readonly Color Parchment = Hex("F4EAD2");
        public static readonly Color ParchmentDark = Hex("E6D7B4");
        public static readonly Color Border = Hex("6B4F33");
        public static readonly Color BorderLight = Hex("A88A5F");
        public static readonly Color Gold = Hex("C99A3B");
        public static readonly Color GoldLight = Hex("F2D48A");
        public static readonly Color Ink = Hex("3A2B1E");
        public static readonly Color InkMuted = Hex("7D6A55");
        public static readonly Color Good = Hex("4E8A3E");
        public static readonly Color Bad = Hex("B6413A");
        public static readonly Color Alert = Hex("D9473F");
        public static readonly Color Heart = Hex("D95C7A");
        public static readonly Color HeaderBand = Hex("D9C597");
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.25f);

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
