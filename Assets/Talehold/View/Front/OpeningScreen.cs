using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 오프닝 네 장 (22.4). 메인 메뉴 덮개 안에서 그린다. 누르면 다음 장, [건너뛰기]는 끝.
    /// 끝나면(보든 건너뛰든) 프로필에 본 것으로 남긴다.
    /// </summary>
    public sealed class OpeningScreen : MonoBehaviour
    {
        GameData _data;
        Action _done;
        List<OpeningModel.Slide> _slides;
        Image _back;
        Text _caption;
        CanvasGroup _fade;
        int _index = -1;
        float _shownAt;

        public static OpeningScreen Show(RectTransform root, GameData data, Action done)
        {
            var go = UiKit.Rect("Opening", root).Fill();
            var screen = go.gameObject.AddComponent<OpeningScreen>();
            screen.Build(data, done);
            return screen;
        }

        void Build(GameData data, Action done)
        {
            _data = data;
            _done = done;
            _slides = OpeningModel.Slides(data);
            var rect = (RectTransform)transform;

            _back = UiKit.Image(rect, "Back", null, Color.black);
            _back.rectTransform.Fill();
            _back.raycastTarget = true; // 아무 곳이나 누르면 다음 장

            var band = UiKit.Image(rect, "Band", null, new Color(0, 0, 0, 0.6f)).rectTransform;
            band.Place(new Vector2(0.5f, 0), new Vector2(0, 80), new Vector2(1920, 170)); // 화면 아래: 지도를 가리지 않게
            _fade = band.gameObject.AddComponent<CanvasGroup>();
            _caption = UiKit.Text(band, "Caption", 36, UiTheme.GoldLight, TextAnchor.MiddleCenter);
            _caption.font = UiTheme.TitleFont;
            _caption.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500, 160));

            var hint = UiKit.Text(rect, "Hint", 18, UiTheme.Parchment, TextAnchor.LowerCenter);
            hint.text = data.Strings.Get("front.opening.next");
            hint.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(800, 30));

            var skip = UiKit.Button(rect, "Skip", Finish, out var label, 20);
            label.text = data.Strings.Get("front.opening.skip");
            ((RectTransform)skip.transform).Place(new Vector2(1, 1), new Vector2(-30, -30), new Vector2(160, 48));
            Next();
        }

        void Next()
        {
            _index++;
            if (_index >= _slides.Count) { Finish(); return; }
            var slide = _slides[_index];
            _caption.text = slide.Text;
            if (slide.Diorama) { _back.sprite = null; _back.color = new Color(0, 0, 0, 0); } // 마지막 장은 디오라마가 비친다
            else
            {
                _back.sprite = MapSprite(slide.Map); // 양피지 지도 (22.4 지도 그림)
                _back.color = Color.white;
                _back.type = Image.Type.Simple;
                _back.preserveAspect = false;
            }
            _shownAt = Time.unscaledTime;
            _fade.alpha = 0;
        }

        readonly Dictionary<string, Sprite> _maps = new Dictionary<string, Sprite>();

        Sprite MapSprite(string overlay)
        {
            if (_maps.TryGetValue(overlay, out var sprite)) return sprite;
            var tex = OpeningMap.Texture(_data.Balance.Front.OpeningMap, overlay);
            sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            _maps[overlay] = sprite;
            return sprite;
        }

        void OnDestroy()
        {
            foreach (var s in _maps.Values) { if (s != null) { Destroy(s.texture); Destroy(s); } }
        }

        void Update()
        {
            if (_index < 0 || _index >= _slides.Count) return;
            float t = Time.unscaledTime - _shownAt;
            _fade.alpha = Mathf.Clamp01(t / Mathf.Max(0.01f, _data.Balance.Front.OpeningFadeSeconds));
            bool pressed = (Mouse.current?.leftButton.wasPressedThisFrame ?? false) || (Keyboard.current?.anyKey.wasPressedThisFrame ?? false);
            if (pressed && OverSkip()) { Finish(); return; } // 단추 클릭을 놓쳐도 건너뛰기는 건너뛴다
            if (pressed && t > 0.2f) { Next(); return; }
            if (t >= _slides[_index].Seconds) Next();
        }

        bool OverSkip()
        {
            var mouse = Mouse.current;
            if (mouse == null) return false;
            var skip = transform.Find("Skip") as RectTransform;
            return skip != null && RectTransformUtility.RectangleContainsScreenPoint(skip, mouse.position.ReadValue(), null);
        }

        void Finish()
        {
            if (_done == null) return;
            var profile = PlayerProfile.Load(PlayerProfile.DefaultPath);
            if (!profile.openingSeen) { profile.openingSeen = true; profile.Save(PlayerProfile.DefaultPath); } // 22.4: 한 번 본 뒤엔 저절로 나오지 않는다
            var done = _done;
            _done = null;
            Destroy(gameObject);
            done();
        }
    }
}
