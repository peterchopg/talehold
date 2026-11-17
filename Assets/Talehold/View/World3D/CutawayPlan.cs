using System.Collections.Generic;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 지붕 걷기 1차: 가림 걷기의 계산 (09 9.17 구현 규칙, 15.2). 순수 함수라 씬 없이 시험한다.
    /// </summary>
    public static class CutawayPlan
    {
        /// <summary>건물 상자: 타일 영역(xMax·yMax는 다음 칸)을 덮고 바닥 0에서 top까지.</summary>
        public static Bounds BoxOf(RectInt area, float top)
        {
            var min = new Vector3(area.x - 0.5f, 0f, -(area.y + area.height - 0.5f));
            var max = new Vector3(area.x + area.width - 0.5f, top, -(area.y - 0.5f));
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }

        /// <summary>카메라 쪽으로 가는 방향(카메라 앞 방향의 반대).</summary>
        public static Vector3 ToCamera(Vector3 cameraForward) => -cameraForward.normalized;

        /// <summary>발 위 probe 높이의 점 가운데 하나라도 상자 안에 있거나, 거기서 카메라 쪽 광선이 상자에 닿으면 가린다.</summary>
        public static bool Occludes(Bounds box, Vector3 foot, IReadOnlyList<float> probes, Vector3 cameraForward)
        {
            var dir = ToCamera(cameraForward);
            for (int i = 0; i < probes.Count; i++) // 매 프레임 부른다: 열거자 할당 없이
            {
                var p = foot + Vector3.up * probes[i];
                if (box.Contains(p)) return true;
                if (box.IntersectRay(new Ray(p, dir))) return true;
            }
            return false;
        }

        /// <summary>벽 바깥 방향이 카메라 쪽 수평 방향과 같은 쪽이면 카메라를 향한 벽이다.</summary>
        public static bool FacesCamera(Vector3 outward, Vector3 cameraForward)
        {
            var toCam = ToCamera(cameraForward);
            toCam.y = 0f;
            return Vector3.Dot(outward, toCam) > 1e-4f;
        }

        /// <summary>걷는가: 마우스 · 고른 주민 가림 · 주민 가림(켜져 있을 때) · 실내 보기.</summary>
        public static bool Open(bool hovered, bool selectedHidden, bool anyHidden, bool occluders, bool interiorView) =>
            interiorView || hovered || selectedHidden || occluders && anyHidden;
    }
}
