using System;
using Talehold.Data;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>설정 화면 (07 7.14 구현 규칙 1차). 메인 메뉴와 일시정지 메뉴가 같은 것을 연다. 닫으면 저장하고 적용한다.</summary>
    public sealed class SettingsScreen
    {
        readonly RectTransform _root;
        readonly GameData _data;
        readonly Action _closed;
        RectTransform _panel;

        public SettingsScreen(RectTransform root, GameData data, Action closed)
        {
            _root = root;
            _data = data;
            _closed = closed;
        }

        GameSettings S => GameSettings.Current;
        SettingsBalance B => _data.Balance.Settings;

        public void Show()
        {
            if (_panel != null) UnityEngine.Object.Destroy(_panel.gameObject);
            var str = _data.Strings;
            _panel = UiKit.Panel(_root, "Settings").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 820));
            var inner = UiKit.Inner(_panel);
            var head = UiKit.Text(inner, "Head", 44, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = str.Get("settings.title");
            head.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(740, 64));

            float y = -110;
            Toggle(inner, "settings.pauseOnPanels", S.pauseOnPanels, v => S.pauseOnPanels = v, ref y);
            int i = Mathf.Max(0, B.AutoPauseOptions.IndexOf(S.autoPauseMin));
            Stepper(inner, "settings.autoPause", str.Get("settings.autoPause." + S.autoPauseMin),
                () => S.autoPauseMin = B.AutoPauseOptions[(i - 1 + B.AutoPauseOptions.Count) % B.AutoPauseOptions.Count],
                () => S.autoPauseMin = B.AutoPauseOptions[(i + 1) % B.AutoPauseOptions.Count], ref y);
            Toggle(inner, "settings.edgeScroll", S.edgeScroll, v => S.edgeScroll = v, ref y);
            Percent(inner, "settings.volume.master", S.masterVolume, v => S.masterVolume = v, 0, 1, B.VolumeStep, ref y);
            Percent(inner, "settings.volume.effects", S.effectsVolume, v => S.effectsVolume = v, 0, 1, B.VolumeStep, ref y);
            Percent(inner, "settings.volume.music", S.musicVolume, v => S.musicVolume = v, 0, 1, B.VolumeStep, ref y);
            Percent(inner, "settings.uiScale", S.uiScale, v => S.uiScale = v, B.UiScaleMin, B.UiScaleMax, B.UiScaleStep, ref y);
            Stepper(inner, "settings.bubbleSeconds", str.Get("settings.seconds", S.bubbleSeconds.ToString("0.#")),
                () => S.bubbleSeconds = Mathf.Max(B.BubbleMin, S.bubbleSeconds - B.BubbleStep),
                () => S.bubbleSeconds = Mathf.Min(B.BubbleMax, S.bubbleSeconds + B.BubbleStep), ref y);

            var soon = UiKit.Text(inner, "Soon", 17, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            soon.text = str.Get("settings.soon");
            soon.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 100), new Vector2(740, 40));
            var close = UiKit.Button(inner, "Close", Close, out var label, 22);
            label.text = str.Get("settings.close");
            ((RectTransform)close.transform).Place(new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(260, 54));
        }

        void Close()
        {
            try { S.Save(GameSettings.DefaultPath); } catch (Exception e) { Debug.LogWarning("[Settings] 저장 실패: " + e.Message); }
            S.Apply();
            if (_panel != null) UnityEngine.Object.Destroy(_panel.gameObject);
            _panel = null;
            _closed?.Invoke();
        }

        void Label(Transform parent, string key, float y)
        {
            var t = UiKit.Text(parent, "Label " + key, 21, UiTheme.Ink, TextAnchor.MiddleLeft);
            t.text = _data.Strings.Get(key);
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(50, y), new Vector2(380, 52));
        }

        void Toggle(Transform parent, string key, bool value, Action<bool> set, ref float y)
        {
            Label(parent, key, y);
            Button(parent, _data.Strings.Get(value ? "settings.on" : "settings.off"), () => { set(!value); Show(); }, new Vector2(-50, y), 260);
            y -= 64;
        }

        void Stepper(Transform parent, string key, string value, Action down, Action up, ref float y)
        {
            Label(parent, key, y);
            Button(parent, "◀", () => { down(); Show(); }, new Vector2(-260, y), 50);
            var t = UiKit.Text(parent, "Value " + key, 20, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.text = value;
            t.rectTransform.Place(new Vector2(1, 1), new Vector2(-105, y), new Vector2(150, 52));
            Button(parent, "▶", () => { up(); Show(); }, new Vector2(-50, y), 50);
            y -= 64;
        }

        void Percent(Transform parent, string key, float value, Action<float> set, float min, float max, float step, ref float y) =>
            Stepper(parent, key, _data.Strings.Get("settings.percent", Mathf.RoundToInt(value * 100).ToString()),
                () => set(Mathf.Clamp(Mathf.Round((value - step) * 100f) / 100f, min, max)),
                () => set(Mathf.Clamp(Mathf.Round((value + step) * 100f) / 100f, min, max)), ref y);

        static void Button(Transform parent, string text, Action click, Vector2 pos, float width)
        {
            var b = UiKit.Button(parent, "Button " + text, click, out var label, 20);
            label.text = text;
            ((RectTransform)b.transform).Place(new Vector2(1, 1), pos, new Vector2(width, 48));
        }
    }
}
