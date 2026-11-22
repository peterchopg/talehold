using UnityEngine;

namespace Talehold.Proto.Diorama
{
    /// <summary>카메라 배경색을 시각에 맞춘다. 하늘 대신 "책상 위 미니어처"의 배경이라 단색이다(9.0.3).</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class DioramaBackground : MonoBehaviour
    {
        public DioramaSky Sky;
        Camera _cam;

        void LateUpdate()
        {
            if (Sky == null) Sky = FindAnyObjectByType<DioramaSky>();
            if (Sky == null) return;
            if (_cam == null) _cam = GetComponent<Camera>();
            _cam.backgroundColor = Sky.BackgroundColor;
        }
    }
}
