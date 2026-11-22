using UnityEngine;
using UnityEngine.Rendering;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 하루의 빛(09 9.0.3·9.0.8): 시각에 따라 햇빛 각도·색, 주변광, 안개 색이 바뀌고 18시 이후 등불과 창이 켜진다.
    /// 기본은 늦가을 오후(15:30)의 낮고 따뜻한 빛. 그림자 쪽은 푸른 주변광으로 대비를 만든다.
    /// </summary>
    public sealed class DioramaSky : MonoBehaviour
    {
        public Light Sun;
        public Light[] Lamps = new Light[0];
        public Renderer[] LampGlows = new Renderer[0];
        public Material GlowOn, GlowOff;
        /// <summary>낮·밤 재질을 통째로 바꾸는 렌더러(2차 시험: 텍스처에 칠해진 창이 밤에만 빛난다).</summary>
        public NightSwap[] NightSwaps = new NightSwap[0];

        [System.Serializable]
        public struct NightSwap
        {
            public Renderer Renderer;
            public Material Day, Night;
        }
        public float Hour = 15.5f;
        public float LampsOn = 18f, LampsOff = 6f;
        /// <summary>남쪽에서 본 해의 방위(도). 오후 해가 화면 왼쪽 뒤에서 비치게 둔다.</summary>
        public float SunYawOffset = -35f;
        bool _lampState = true;
        bool _first = true;

        // 시각별 색 (0, 5, 7, 10, 15, 17.5, 19, 21, 24)
        static readonly float[] Keys = { 0f, 5f, 7f, 10f, 15f, 17.5f, 19f, 21f, 24f };
        static readonly Color[] SunColors =
        {
            new Color(0.45f, 0.55f, 0.85f), new Color(0.55f, 0.55f, 0.80f), new Color(1.00f, 0.70f, 0.50f),
            new Color(1.00f, 0.92f, 0.80f), new Color(1.00f, 0.82f, 0.60f), new Color(1.00f, 0.62f, 0.38f),
            new Color(0.90f, 0.45f, 0.40f), new Color(0.45f, 0.55f, 0.85f), new Color(0.45f, 0.55f, 0.85f),
        };
        static readonly float[] SunIntensity = { 0.35f, 0.35f, 0.8f, 1.25f, 1.3f, 1.0f, 0.5f, 0.35f, 0.35f };
        static readonly Color[] SkyAmb =
        {
            new Color(0.24f, 0.29f, 0.44f), new Color(0.26f, 0.29f, 0.44f), new Color(0.55f, 0.55f, 0.62f),
            new Color(0.58f, 0.66f, 0.76f), new Color(0.56f, 0.62f, 0.72f), new Color(0.52f, 0.50f, 0.58f),
            new Color(0.34f, 0.32f, 0.46f), new Color(0.24f, 0.29f, 0.44f), new Color(0.24f, 0.29f, 0.44f),
        };
        static readonly Color[] Background =
        {
            new Color(0.10f, 0.12f, 0.18f), new Color(0.14f, 0.15f, 0.22f), new Color(0.80f, 0.66f, 0.56f),
            new Color(0.80f, 0.78f, 0.70f), new Color(0.86f, 0.76f, 0.60f), new Color(0.82f, 0.60f, 0.46f),
            new Color(0.36f, 0.30f, 0.38f), new Color(0.12f, 0.14f, 0.20f), new Color(0.10f, 0.12f, 0.18f),
        };

        public Color BackgroundColor { get; private set; }

        void Update() { Apply(); }

        public void Apply()
        {
            Hour = Mathf.Repeat(Hour, 24f);
            int i = 0;
            while (i < Keys.Length - 2 && Hour >= Keys[i + 1]) i++;
            float t = Mathf.InverseLerp(Keys[i], Keys[i + 1], Hour);
            // 해: 6시 동쪽에서 떠 18시 서쪽으로. 늦가을이라 한낮에도 높이 45°를 넘지 않는다
            float day = Mathf.InverseLerp(6f, 18.5f, Hour);
            bool isDay = Hour > 5.5f && Hour < 19.5f;
            float elev = isDay ? Mathf.Lerp(8f, 45f, Mathf.Sin(Mathf.Clamp01(day) * Mathf.PI)) : 35f;
            float azim = isDay ? Mathf.Lerp(90f, 270f, Mathf.Clamp01(day)) + SunYawOffset : 200f; // 밤에는 달빛
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler(elev, azim, 0);
                Sun.color = Color.Lerp(SunColors[i], SunColors[i + 1], t);
                Sun.intensity = Mathf.Lerp(SunIntensity[i], SunIntensity[i + 1], t);
                Sun.shadowStrength = isDay ? 0.85f : 0.6f;
            }
            var sky = Color.Lerp(SkyAmb[i], SkyAmb[i + 1], t);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = Color.Lerp(sky, new Color(0.62f, 0.52f, 0.40f), 0.45f) * 0.9f;
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.24f, 0.18f) * Mathf.Lerp(0.5f, 1f, isDay ? 1 : 0);
            BackgroundColor = Color.Lerp(Background[i], Background[i + 1], t);
            RenderSettings.fogColor = BackgroundColor;

            bool lamps = Hour >= LampsOn || Hour < LampsOff;
            if (lamps != _lampState || _first)
            {
                _lampState = lamps;
                _first = false;
                for (int k = 0; k < Lamps.Length; k++) if (Lamps[k] != null) Lamps[k].enabled = lamps;
                for (int k = 0; k < LampGlows.Length; k++)
                    if (LampGlows[k] != null) LampGlows[k].sharedMaterial = lamps ? GlowOn : GlowOff;
                for (int k = 0; k < NightSwaps.Length; k++)
                    if (NightSwaps[k].Renderer != null) NightSwaps[k].Renderer.sharedMaterial = lamps ? NightSwaps[k].Night : NightSwaps[k].Day;
            }
        }
    }
}
