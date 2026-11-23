using UnityEngine;

namespace Talehold.View
{
    /// <summary>
    /// 화이트박스용으로 코드에서 만드는 스프라이트와 글꼴 (09 9.6 "단색 마름모, 이름이 적힌 상자").
    /// 실제 아트가 들어오면 이 클래스를 쓰는 곳을 바꾼다.
    /// </summary>
    public static class WhiteboxSprites
    {
        /// <summary>타일 규격 128×64 px, Grid 셀 (1, 0.5)에 맞는 흰 마름모 (09 9.5).</summary>
        public static Sprite Diamond(int width = 128, int height = 64)
        {
            var tex = NewTexture(width, height);
            var pixels = new Color32[width * height];
            float cx = (width - 1) / 2f, cy = (height - 1) / 2f;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float d = Mathf.Abs(x - cx) / (width / 2f) + Mathf.Abs(y - cy) / (height / 2f);
                    // 가장자리를 살짝 어둡게 해 칸 경계가 보이게 한다.
                    byte v = d <= 0.94f ? (byte)255 : d <= 1f ? (byte)200 : (byte)0;
                    pixels[y * width + x] = new Color32(v, v, v, d <= 1f ? (byte)255 : (byte)0);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
        }

        /// <summary>캐릭터 표식: 흰 원. 지름 = size / pixelsPerUnit.</summary>
        public static Sprite Disc(int size = 64, float pixelsPerUnit = 160f)
        {
            var tex = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float c = (size - 1) / 2f, r = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / r;
                    byte v = d <= 0.8f ? (byte)255 : (byte)40;
                    pixels[y * size + x] = new Color32(v, v, v, d <= 1f ? (byte)255 : (byte)0);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.2f), pixelsPerUnit);
        }

        /// <summary>흰 사각형 1×1 유닛(가운데 기준). 크기는 localScale로 정한다.</summary>
        public static Sprite Box(int size = 8)
        {
            var tex = NewTexture(size, size);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static Font _font;

        /// <summary>본문 글꼴 (07 7.12): 번들 글꼴(Resources/Fonts)을 먼저 쓰고, 없으면 한글이 나오는 OS 글꼴.</summary>
        public static Font Font => _font != null ? _font : _font = LoadFont(new[] { BodyFont, "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" });

        /// <summary>번들 본문 글꼴 이름 (Resources/Fonts/{이름}.ttf, SIL OFL 1.1).</summary>
        public const string BodyFont = "NanumGothic-Regular";

        /// <summary>이름 목록에서 Resources/Fonts에 있는 첫 글꼴, 없으면 같은 목록을 OS 글꼴로 찾는다.</summary>
        public static Font LoadFont(string[] names)
        {
            foreach (var name in names)
            {
                var bundled = Resources.Load<Font>("Fonts/" + name);
                if (bundled != null) return bundled;
            }
            return Font.CreateDynamicFontFromOSFont(names, 32);
        }

        public static TextMesh Label(Transform parent, string text, Vector3 localPos, Color color, int sortingOrder, float size = 0.05f)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = Font;
            tm.fontSize = 32;
            tm.characterSize = size;
            tm.anchor = TextAnchor.LowerCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            tm.text = text;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Font.material;
            mr.sortingOrder = sortingOrder;
            return tm;
        }

        static Texture2D NewTexture(int w, int h) =>
            new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
    }
}
