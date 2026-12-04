using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// Main3D 카메라와 빛(09 9.0.2, 9.0.3, 9.0.12): 원근 30°, 기울기 32°/40°/52°(확대와 함께), 자유 회전,
    /// 휠 연속 확대, 끌기·WASD 이동. 해·주변광·등불·창은 Sim 시계를 따른다.
    /// </summary>
    public sealed class Main3DCamera : MonoBehaviour
    {
        Main3DConfig.CameraConfig _c;
        RectInt _bounds;
        float _zoom, _zoomGoal;
        bool _dragging;
        Vector3 _dragAnchor;

        public Camera Camera { get; private set; }
        public Light Sun { get; private set; }
        public Vector3 Target;
        public float Yaw = 25f;
        public System.Func<Vector3, float> GroundHeight { get; set; }
        public readonly List<Light> Lamps = new List<Light>();
        public readonly List<(Renderer r, Material day, Material night)> NightSwaps = new List<(Renderer, Material, Material)>();
        bool? _lampState;

        /// <summary>지금 확대 정도(0 가까이 ~ 1 멀리).</summary>
        public float Zoom01 => _zoom;
        public float DefaultZoom01 => Mathf.InverseLerp(_c.distNear, _c.distFar, _c.distDefault);
        public float Distance => Mathf.Lerp(_c.distNear, _c.distFar, _zoom);
        public float Pitch
        {
            get
            {
                float d = DefaultZoom01;
                return _zoom <= d
                    ? Mathf.Lerp(_c.pitchNear, _c.pitchDefault, d <= 0 ? 1 : _zoom / d)
                    : Mathf.Lerp(_c.pitchDefault, _c.pitchFar, (_zoom - d) / Mathf.Max(0.0001f, 1 - d));
            }
        }

        public void Build(Main3DConfig.CameraConfig config, RectInt mapTiles, VolumeProfile post, int rendererIndex)
        {
            _c = config;
            _bounds = mapTiles;
            Camera = gameObject.AddComponent<Camera>();
            Camera.fieldOfView = _c.fov;
            Camera.nearClipPlane = 0.3f;
            Camera.farClipPlane = 400f;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(0.16f, 0.19f, 0.14f);
            var data = gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            if (rendererIndex >= 0) data.SetRenderer(rendererIndex);
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            if (post != null)
            {
                var v = new GameObject("Post").AddComponent<Volume>();
                v.transform.SetParent(transform, false);
                v.isGlobal = true;
                v.sharedProfile = post;
            }
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(transform.parent, false);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            Sun = sun;
            _zoom = _zoomGoal = DefaultZoom01;
            Apply();
        }

        public void SetZoom01(float z) { _zoom = _zoomGoal = Mathf.Clamp01(z); Apply(); }

        public void SetMapBounds(RectInt mapTiles) => _bounds = mapTiles;

        public void Apply()
        {
            Target.x = Mathf.Clamp(Target.x, _bounds.xMin - 2, _bounds.xMax + 1);
            Target.z = Mathf.Clamp(Target.z, -(_bounds.yMax + 1), -(_bounds.yMin - 2));
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.SetPositionAndRotation(Target - rot * Vector3.forward * Distance, rot);
        }

        /// <summary>시각(0~24): 해 각도·색, 주변광, 등불·창 켜기(9.0.3).</summary>
        public void ApplyHour(float hour)
        {
            var (elev, azim, day) = Main3DPlan.Sun(hour);
            Sun.transform.rotation = Quaternion.Euler(elev, azim, 0);
            float warm = day ? Mathf.Clamp01(1f - Mathf.Abs(hour - 12.5f) / 6.5f) : 0f;
            Sun.color = day ? Color.Lerp(new Color(1f, 0.62f, 0.38f), new Color(1f, 0.9f, 0.76f), warm) : new Color(0.45f, 0.55f, 0.85f);
            Sun.intensity = day ? Mathf.Lerp(0.8f, 1.3f, warm) : _c.nightSun; // 밤에도 윤곽이 읽히게 (09 9.0.2 밤)
            var sky = day ? Color.Lerp(new Color(0.52f, 0.5f, 0.58f), new Color(0.58f, 0.66f, 0.76f), warm) : new Color(0.24f, 0.29f, 0.44f) * _c.nightAmbient;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = Color.Lerp(sky, new Color(0.62f, 0.52f, 0.4f), 0.45f) * 0.9f;
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.24f, 0.18f) * (day ? 1f : 0.5f * _c.nightAmbient);
            Camera.backgroundColor = day ? new Color(0.22f, 0.27f, 0.18f) : new Color(0.08f, 0.1f, 0.12f);
            bool lamps = Main3DPlan.LampsOn(hour);
            if (_lampState == lamps) return;
            _lampState = lamps;
            foreach (var l in Lamps) if (l != null) l.enabled = lamps;
            foreach (var (r, d, n) in NightSwaps) if (r != null) r.sharedMaterial = lamps ? n : d;
        }

        /// <summary>화면 점 → 바닥 평면(y=0) 위 칸.</summary>
        public SimTile? TileUnder(Vector2 screen)
        {
            var ray = Camera.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return null;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0) return null;
            var p = ray.origin + ray.direction * t;
            if (GroundHeight != null)
            {
                float above = Mathf.Max(0, (8f - ray.origin.y) / ray.direction.y);
                float below = (-5f - ray.origin.y) / ray.direction.y;
                for (float at = above; at <= below; at += 0.4f)
                {
                    var q = ray.GetPoint(at);
                    if (q.y > GroundHeight(q)) continue;
                    float lo = Mathf.Max(above, at - 0.4f), hi = at;
                    for (int i = 0; i < 5; i++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        var test = ray.GetPoint(mid);
                        if (test.y > GroundHeight(test)) lo = mid;
                        else hi = mid;
                    }
                    p = ray.GetPoint(hi);
                    break;
                }
            }
            return new SimTile(Mathf.RoundToInt(p.x), Mathf.RoundToInt(-p.z));
        }

        public Vector3 ToScreen(Vector3 world) => Camera.WorldToScreenPoint(world);

        /// <summary>키보드·마우스 카메라 조작. 이동했으면 참(따라가기 해제용).</summary>
        public bool HandleInput(bool pointerOverUi)
        {
            bool moved = false;
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.qKey.isPressed) Yaw += _c.rotateSpeed * dt;
                if (kb.eKey.isPressed) Yaw -= _c.rotateSpeed * dt;
                var move = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
                if (move != Vector2.zero)
                {
                    Target += Quaternion.Euler(0, Yaw, 0) * new Vector3(move.x, 0, move.y) * (_c.panSpeed * Distance * 0.5f * dt);
                    moved = true;
                }
            }
            if (mouse != null && Front.GameSettings.Current.edgeScroll && Application.isFocused) // 화면 가장자리 스크롤 (07 7.14)
            {
                var p = mouse.position.ReadValue();
                int edge = Front.GameSettings.EdgePixels;
                var move = Vector2.zero;
                if (p.x <= edge) move.x -= 1; else if (p.x >= Screen.width - edge) move.x += 1;
                if (p.y <= edge) move.y -= 1; else if (p.y >= Screen.height - edge) move.y += 1;
                if (move != Vector2.zero)
                {
                    Target += Quaternion.Euler(0, Yaw, 0) * new Vector3(move.x, 0, move.y) * (_c.panSpeed * Distance * 0.5f * dt);
                    moved = true;
                }
            }
            if (mouse != null && !pointerOverUi)
            {
                float s = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(s) > 0.01f) _zoomGoal = Mathf.Clamp01(_zoomGoal - Mathf.Sign(s) * _c.zoomStep);
                if (mouse.middleButton.isPressed) Yaw += mouse.delta.ReadValue().x * 0.25f;
                // 왼쪽 끌기: 바닥을 잡고 끈다(클릭과 구분: 몇 픽셀 이상 움직였을 때만)
                if (mouse.leftButton.wasPressedThisFrame) { _dragging = false; _dragAnchor = mouse.position.ReadValue(); }
                if (mouse.leftButton.isPressed && !_dragging && (mouse.position.ReadValue() - (Vector2)_dragAnchor).sqrMagnitude > 64f) _dragging = true;
                if (_dragging && mouse.leftButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    float k = Distance * 0.0016f;
                    Target -= Quaternion.Euler(0, Yaw, 0) * new Vector3(d.x * k, 0, d.y * k);
                    moved = true;
                }
            }
            _zoom = Mathf.Lerp(_zoom, _zoomGoal, 1f - Mathf.Exp(-_c.zoomLerp * dt));
            Apply();
            return moved;
        }

        /// <summary>이번 왼쪽 클릭이 끌기였나(끌기면 선택하지 않는다).</summary>
        public bool WasDrag => _dragging;
    }
}
