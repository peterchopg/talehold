using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 배치 편집기 손잡이 (09 9.0.12): 3D 가구 하나가 어느 데이터에서 왔는지 기억한다.
    /// 보기 전용 표시다. 옮긴 위치는 에디터 창(Talehold/Main3D/배치 편집기)이 데이터 파일에 저장한다.
    /// </summary>
    public sealed class PlacementHandle : MonoBehaviour
    {
        /// <summary>출처: facility:시설:레벨:순서 · map:순서 · decor:장소.</summary>
        public string source;
        public string type;
        public string place;
        /// <summary>모델 ID (방향 보정 키).</summary>
        public string model;
        /// <summary>지은 때의 칸.</summary>
        public int tileX, tileY;
        /// <summary>지은 때의 세계 위치·크기와 그때의 높이(유닛).</summary>
        public Vector3 originalPosition, originalScale;
        public float originalHeight;

        public bool Movable => source != null && source.StartsWith("facility:");

        /// <summary>지은 때부터 옮긴 칸 수 (x 오른쪽, y 앞쪽 = 세계 −z).</summary>
        public Vector2Int TileDelta
        {
            get
            {
                var d = transform.position - originalPosition;
                return new Vector2Int(Mathf.RoundToInt(d.x), Mathf.RoundToInt(-d.z));
            }
        }

        /// <summary>격자 맞춤: 옮긴 칸 수만큼 정확히 옮긴 자리로 붙인다(높이는 지은 때 그대로).</summary>
        public void Snap()
        {
            var d = TileDelta;
            transform.position = originalPosition + new Vector3(d.x, 0f, -d.y);
        }
    }
}
