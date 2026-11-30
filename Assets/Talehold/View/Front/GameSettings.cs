using System;
using System.Collections.Generic;
using System.IO;
using Talehold.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 설정 (07 7.14 구현 규칙 1차). persistentDataPath/settings.json, 런 저장과 따로. Sim은 모른다.
    /// 값이 없는 파일·깨진 파일은 balance.settings 기본값.
    /// </summary>
    [Serializable]
    public sealed class GameSettings
    {
        public bool pauseOnPanels = true;
        public int autoPauseMin = 4;
        public bool edgeScroll;
        public float masterVolume = 0.8f, effectsVolume = 0.8f, musicVolume = 0.8f;
        public float uiScale = 1f;
        public float bubbleSeconds = 3f;

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "settings.json");

        static GameSettings _current;
        /// <summary>지금 설정. 처음 부를 때 읽는다(없으면 기본값).</summary>
        public static GameSettings Current => _current ??= Load(DefaultPath, null);

        public static GameSettings Defaults(SettingsBalance b)
        {
            b ??= new SettingsBalance();
            return new GameSettings
            {
                pauseOnPanels = b.PauseOnPanels, autoPauseMin = b.AutoPauseMin, edgeScroll = b.EdgeScroll,
                masterVolume = b.Volume, effectsVolume = b.Volume, musicVolume = b.Volume, uiScale = b.UiScale, bubbleSeconds = b.BubbleSeconds,
            };
        }

        public static GameSettings Load(string path, SettingsBalance b)
        {
            var defaults = Defaults(b);
            try
            {
                if (!File.Exists(path)) return defaults;
                var s = JsonUtility.FromJson<GameSettings>(File.ReadAllText(path));
                if (s == null) return defaults;
                s.Clamp(b);
                return s;
            }
            catch (Exception) { return defaults; }
        }

        /// <summary>데이터를 읽은 뒤 기본값·범위를 맞춘다 (파일이 없으면 balance 기본값).</summary>
        public static void Init(SettingsBalance b)
        {
            _current = Load(DefaultPath, b);
            EdgePixels = (b ?? new SettingsBalance()).EdgePixels;
        }

        /// <summary>가장자리 스크롤 폭(픽셀). 설정 파일이 아니라 balance.settings.</summary>
        public static int EdgePixels { get; private set; } = 8;

        public void Clamp(SettingsBalance b)
        {
            b ??= new SettingsBalance();
            masterVolume = Mathf.Clamp01(masterVolume);
            effectsVolume = Mathf.Clamp01(effectsVolume);
            musicVolume = Mathf.Clamp01(musicVolume);
            uiScale = Mathf.Clamp(uiScale, b.UiScaleMin, b.UiScaleMax);
            bubbleSeconds = Mathf.Clamp(bubbleSeconds, b.BubbleMin, b.BubbleMax);
            if (!b.AutoPauseOptions.Contains(autoPauseMin)) autoPauseMin = b.AutoPauseMin;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(this, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        /// <summary>이 사실 중요도에서 멈출까 (7.7): Life에서 autoPauseMin 이상. 0이면 끔.</summary>
        public bool PausesOn(int importance) => autoPauseMin > 0 && importance >= autoPauseMin;

        // ---------- 적용 ----------

        static readonly Dictionary<CanvasScaler, Vector2> BaseResolution = new Dictionary<CanvasScaler, Vector2>();
        static readonly HashSet<CanvasScaler> Exempt = new HashSet<CanvasScaler>();

        /// <summary>글자 크기 배율을 받지 않는 덮개: 시작 화면처럼 화면 전체를 정해진 크기로 짠 것 (07 7.14 구현 규칙).</summary>
        public static void ExemptFromScale(CanvasScaler scaler) { if (scaler != null) Exempt.Add(scaler); }

        /// <summary>음량과 화면 덮개 배율을 지금 장면에 적용한다. 덮개를 새로 지은 뒤에도 부른다.</summary>
        public void Apply()
        {
            AudioListener.volume = masterVolume;
            foreach (var scaler in UnityEngine.Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
            {
                if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize || Exempt.Contains(scaler)) continue;
                if (!BaseResolution.TryGetValue(scaler, out var baseRes)) BaseResolution[scaler] = baseRes = scaler.referenceResolution;
                scaler.referenceResolution = baseRes / Mathf.Max(0.1f, uiScale); // 기준 해상도를 줄이면 글자·창이 커진다
            }
        }
    }
}
