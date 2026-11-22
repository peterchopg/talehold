using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// Kingdoms and Castles식 내려다보기 카메라(09 9.0.2).
    /// 원근 30°, 기울기는 확대와 함께 40°(가까이)~50°(기본)~60°(멀리), 방위 자유 회전, 연속 확대(세 지점에서 살짝 멈춤), 끌기·WASD 이동.
    /// </summary>
    public sealed class DioramaCamera : MonoBehaviour
    {
        public CameraData Config = new CameraData();
        public Rect Bounds = new Rect(0, 0, 28, 20);

        public Vector3 Target;
        public float Yaw = 35f;
        /// <summary>0 = 가장 가까이, 1 = 가장 멀리. 기본 줌은 distDefault에 해당하는 값.</summary>
        public float Zoom01;
        float _zoomGoal;
        Vector3 _dragAnchor;
        bool _dragging;
        public bool InputEnabled = true;
        /// <summary>심도(틸트시프트 흉내): 초점을 늘 카메라와 목표점 사이 거리에 맞춘다(9.0.3).</summary>
        public Volume PostVolume;
        DepthOfField _dof;

        public Camera Cam { get; private set; }

        void Awake()
        {
            Cam = GetComponent<Camera>();
            _zoomGoal = Zoom01;
        }

        public float DefaultZoom01 => Mathf.InverseLerp(Config.distNear, Config.distFar, Config.distDefault);

        public float Distance => Mathf.Lerp(Config.distNear, Config.distFar, Zoom01);

        /// <summary>기울기: 가까이 40° → 기본 50° → 멀리 60°, 기본 지점을 꺾는 두 구간 선형.</summary>
        public float Pitch
        {
            get
            {
                float d = DefaultZoom01;
                return Zoom01 <= d
                    ? Mathf.Lerp(Config.pitchNear, Config.pitchDefault, d <= 0 ? 1 : Zoom01 / d)
                    : Mathf.Lerp(Config.pitchDefault, Config.pitchFar, (Zoom01 - d) / Mathf.Max(0.0001f, 1 - d));
            }
        }

        public void SetZoomImmediate(float z01) { Zoom01 = _zoomGoal = Mathf.Clamp01(z01); }

        void Update()
        {
            if (InputEnabled) HandleInput(Time.unscaledDeltaTime);
            Zoom01 = Mathf.Lerp(Zoom01, _zoomGoal, 1f - Mathf.Exp(-Config.zoomLerp * Time.unscaledDeltaTime));
            Apply();
        }

        void HandleInput(float dt)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.qKey.isPressed) Yaw += Config.rotateSpeed * dt;
                if (kb.eKey.isPressed) Yaw -= Config.rotateSpeed * dt;
                if (kb.nKey.wasPressedThisFrame) Yaw = 0f; // [북쪽 맞춤]
                var move = Vector2.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1;
                if (move != Vector2.zero)
                {
                    var q = Quaternion.Euler(0, Yaw, 0);
                    Target += q * new Vector3(move.x, 0, move.y) * (Config.panSpeed * Distance * 0.5f * dt);
                }
            }
            if (mouse == null) return;
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                _zoomGoal = Mathf.Clamp01(_zoomGoal - Mathf.Sign(wheel) * Config.zoomStep);
                // 기본·멀리·가까이 세 지점에서 살짝 멈춘다(07 7.3의 3단계): 가까이 가면 그 지점으로 끌린다
                float d = DefaultZoom01;
                if (Mathf.Abs(_zoomGoal - d) < Config.zoomStep * Config.detentPull) _zoomGoal = d;
            }
            if (mouse.middleButton.isPressed)
                Yaw += mouse.delta.ReadValue().x * Config.dragRotateSpeed;
            // 왼쪽 끌기: 잡은 바닥 점이 손가락을 따라오도록
            var es = UnityEngine.EventSystems.EventSystem.current;
            bool overUi = es != null && es.IsPointerOverGameObject();
            if (mouse.leftButton.wasPressedThisFrame && !overUi && GroundPoint(mouse.position.ReadValue(), out _dragAnchor)) _dragging = true;
            if (!mouse.leftButton.isPressed) _dragging = false;
            if (_dragging && GroundPoint(mouse.position.ReadValue(), out var now))
            {
                Target += _dragAnchor - now;
                Apply();
            }
        }

        public void Apply()
        {
            Target.x = Mathf.Clamp(Target.x, Bounds.xMin, Bounds.xMax);
            Target.z = Mathf.Clamp(Target.z, Bounds.yMin, Bounds.yMax);
            Target.y = 0;
            if (Cam == null) Cam = GetComponent<Camera>();
            Cam.fieldOfView = Config.fov;
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.SetPositionAndRotation(Target - rot * Vector3.forward * Distance, rot);
            if (_dof == null && PostVolume != null)
                (Application.isPlaying ? PostVolume.profile : PostVolume.sharedProfile).TryGet(out _dof);
            if (_dof != null) _dof.focusDistance.value = Distance;
        }

        /// <summary>화면 점 → 카메라 광선 → 바닥 평면(y=0).</summary>
        public bool GroundPoint(Vector2 screen, out Vector3 point)
        {
            var ray = Cam.ScreenPointToRay(screen);
            point = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t <= 0) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }

        public Vector3 FlatForward
        {
            get { var f = transform.forward; f.y = 0; return f.sqrMagnitude < 1e-6f ? Vector3.forward : f.normalized; }
        }
    }
}
