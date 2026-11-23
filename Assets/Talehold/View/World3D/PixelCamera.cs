using Talehold.Data;
using Talehold.View.Map;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도트 렌더 카메라 (09 9.17 1단계). 화면 ÷ 배율 크기의 렌더 텍스처에 직교로 그리고, 화면 맨 뒤 캔버스에 정수배로 띄운다.
    /// 배율은 단계로만 바뀌고, 카메라는 렌더 칸 단위로 맞춰 움직인다(도트 떨림 방지).
    /// </summary>
    public sealed class PixelCamera : MonoBehaviour
    {
        World3dBalance _b;
        Camera _cam;
        RenderTexture _rt;
        RawImage _screen;
        Volume _volume;
        Vector3 _target;
        bool _flat;

        /// <summary>등각 도트 2D 비교 시험(09 9.19): 기울이지 않고 XY 평면을 정면으로 본다.</summary>
        public bool Native { get; private set; }
        float _yaw;
        public void Orbit(float direction) => _yaw += direction * 75f * Time.unscaledDeltaTime;

        public bool Flat => _flat;

        public Camera Camera => _cam;
        public int Scale { get; private set; }
        /// <summary>화면 크기를 정해 둔다(스냅샷 도구). null이면 실제 화면.</summary>
        public Vector2Int? ScreenOverride;
        public int ScreenWidth => ScreenOverride?.x ?? Screen.width;
        public int ScreenHeight => ScreenOverride?.y ?? Screen.height;
        /// <summary>카메라가 바라보는 바닥 점 (월드).</summary>
        public Vector3 Target { get => _target; set => _target = _flat ? new Vector3(value.x, value.y, 0f) : new Vector3(value.x, 0f, value.z); }

        public void Build(World3dBalance b, bool flat = false, bool native = false)
        {
            _b = b;
            _flat = flat;
            Native = native;
            _yaw = b.Yaw;
            Scale = b.DefaultScale;

            var camGo = new GameObject("Pixel Camera");
            camGo.transform.SetParent(transform, false);
            _cam = camGo.AddComponent<Camera>();
            _cam.orthographic = !native;
            _cam.fieldOfView = 30f;
            if (native) _cam.depth = 1;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 400f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = PlaceholderArt.Hex(b.Background);
            var data = _cam.GetUniversalAdditionalCameraData();
            int index = UniversalRendererIndex();
            if (index >= 0) data.SetRenderer(index);
            data.renderShadows = true;
            data.renderPostProcessing = true;

            _volume = gameObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(b.Bloom);
            bloom.threshold.Override(b.BloomThreshold);
            profile.Add<Vignette>(true).intensity.Override(b.Vignette);
            _volume.sharedProfile = profile;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.type = LightType.Directional;
            sun.color = PlaceholderArt.Hex(b.Light.Color);
            sun.intensity = b.Light.Intensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = b.Light.ShadowStrength;
            sun.transform.rotation = Quaternion.Euler(b.Light.Pitch, b.Light.Yaw, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = PlaceholderArt.Hex(b.Light.Sky);
            RenderSettings.ambientEquatorColor = PlaceholderArt.Hex(b.Light.Equator);
            RenderSettings.ambientGroundColor = PlaceholderArt.Hex(b.Light.Ground);

            if (native) { Apply(); return; }

            // 화면 맨 뒤 캔버스: HUD(오버레이)보다 아래
            var canvas = new GameObject("Pixel Screen").AddComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1000;
            _screen = new GameObject("Image").AddComponent<RawImage>();
            _screen.transform.SetParent(canvas.transform, false);
            _screen.raycastTarget = false;
            var rt = _screen.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            Apply();
        }

        /// <summary>파이프라인 렌더러 목록에서 Universal(3D) 렌더러의 순번. 없으면 −1(기본 렌더러).</summary>
        static int UniversalRendererIndex()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return -1;
            var list = urp.rendererDataList;
            for (int i = 0; i < list.Length; i++) if (list[i] is UniversalRendererData) return i;
            return -1;
        }

        public void StepScale(int dir) => Scale = World3dPlan.StepScale(_b.Scales, Scale, dir);

        /// <summary>바닥 평면에서 카메라 기준 오른쪽·위쪽으로 움직인다(키보드 이동).</summary>
        public void Pan(Vector2 dir, float dt)
        {
            var rot = Quaternion.Euler(0f, _yaw, 0f);
            var right = _flat ? Vector3.right : rot * Vector3.right;
            var up = _flat ? Vector3.up : rot * Vector3.forward;
            float speed = _b.PanSpeed * (_b.Scales.Count > 0 ? (float)_b.DefaultScale / Scale : 1f);
            _target += (right * dir.x + up * dir.y) * speed * dt;
        }

        void LateUpdate() => Apply();

        /// <summary>화면 크기에 맞춰 렌더 텍스처·직교 크기·위치를 정하고 띄운다.</summary>
        public void Apply()
        {
            if (_cam == null) return;
            var (w, h, ortho) = World3dPlan.RenderSize(ScreenWidth, ScreenHeight, Scale, _b.UnitsPerTexel);
            if (Native) { Place(ortho); return; }
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) { _cam.targetTexture = null; _rt.Release(); }
                _rt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Point };
                _cam.targetTexture = _rt;
                _screen.texture = _rt;
            }
            _screen.rectTransform.sizeDelta = new Vector2(w * Scale, h * Scale);
            Place(ortho);
        }

        void Place(float ortho)
        {
            _cam.orthographicSize = ortho;
            var rot = _flat ? Quaternion.identity : Quaternion.Euler(Native ? 50f : _b.Pitch, _yaw, 0f);
            var tr = _cam.transform;
            tr.rotation = rot;
            if (Native)
            {
                tr.position = _target - tr.forward * (ortho / Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
                return;
            }
            tr.position = _target - rot * Vector3.forward * 150f;
            // 렌더 칸 단위로 맞춘다
            float t = _b.UnitsPerTexel;
            var local = Quaternion.Inverse(rot) * tr.position;
            local.x = Mathf.Round(local.x / t) * t;
            local.y = Mathf.Round(local.y / t) * t;
            tr.position = rot * local;
        }

        /// <summary>카메라 앞 방향(월드).</summary>
        public Vector3 Forward => Quaternion.Euler(Native ? 50f : _b.Pitch, _yaw, 0f) * Vector3.forward;

        /// <summary>화면 점(픽셀) 아래의 바닥 칸. 바닥을 못 맞히면 null.</summary>
        public SimTile? TileUnder(Vector2 screen)
        {
            if (_flat) return World2dPlan.ToTile(FlatPointUnder(screen));
            var ray = _cam.ScreenPointToRay(Native ? screen : screen / Mathf.Max(1, Scale)); // 카메라는 낮은 해상도 텍스처에 그린다
            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float d) ? World3dPlan.ToTile(ray.GetPoint(d)) : (SimTile?)null;
        }

        public Vector3 FlatPointUnder(Vector2 screen) => _cam.ScreenToWorldPoint(screen / Mathf.Max(1, Scale));

        /// <summary>월드 점의 화면 좌표(픽셀). 말풍선·아이콘이 쓴다(3단계).</summary>
        public Vector2 ToScreen(Vector3 world) => (Vector2)_cam.WorldToScreenPoint(world) * (Native ? 1 : Scale);

        /// <summary>스냅샷: outW×outH 화면을 scale배로 그린 그림(정수배 최근접 확대).</summary>
        public Texture2D Capture(int outW, int outH, int scale)
        {
            var (w, h, ortho) = World3dPlan.RenderSize(outW, outH, scale, _b.UnitsPerTexel);
            var prevTarget = _cam.targetTexture;
            var rt = new RenderTexture(w, h, 24) { filterMode = FilterMode.Point };
            _cam.targetTexture = rt;
            _cam.aspect = (float)w / h;
            Place(ortho);
            _cam.Render();
            RenderTexture.active = rt;
            var low = new Texture2D(w, h, TextureFormat.RGB24, false);
            low.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            low.Apply();
            RenderTexture.active = null;
            _cam.targetTexture = prevTarget;
            _cam.ResetAspect();
            Object.DestroyImmediate(rt);
            var src = low.GetPixels32();
            var dst = new Color32[outW * outH];
            for (int y = 0; y < outH; y++)
                for (int x = 0; x < outW; x++)
                    dst[y * outW + x] = src[Mathf.Min(h - 1, y / scale) * w + Mathf.Min(w - 1, x / scale)];
            var big = new Texture2D(outW, outH, TextureFormat.RGB24, false);
            big.SetPixels32(dst);
            big.Apply();
            return big;
        }
    }
}
