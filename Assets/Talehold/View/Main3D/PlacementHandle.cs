using System;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 배치 편집기 손잡이 (09 9.0.12): 3D 가구 하나가 어느 데이터에서 왔는지 기억한다.
    /// 보기 전용 표시다. 옮긴 위치는 에디터 창(Talehold/Main3D/배치 편집기)이 데이터 파일에 저장한다.
    /// </summary>
    public sealed class PlacementHandle : MonoBehaviour
    {
        /// <summary>시설·지도 가구의 출처 또는 자동 배치 고정 키.</summary>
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

        public bool Movable => IsFixed || (source != null &&
            (source.StartsWith("facility:", StringComparison.Ordinal) || source.StartsWith("map:", StringComparison.Ordinal)));
        public bool IsFixed => FixedEdit != null;
        public bool FixedChanged => IsFixed && (FixedEdit.Dx != _saved.Dx || FixedEdit.Dy != _saved.Dy ||
            FixedEdit.Yaw != _saved.Yaw || FixedEdit.Scale != _saved.Scale || FixedEdit.Removed != _saved.Removed);
        public PlacementOverride FixedEdit { get; private set; }
        PlacementOverride _saved;
        Vector3 _anchor, _basePosition;
        Quaternion _baseRotation;
        Func<Tile, bool> _validTile;
        Func<Vector3, float> _floorHeight;
        Renderer[] _renderers;
        public Renderer[] Renderers => _renderers ??= GetComponentsInChildren<Renderer>(true);

        public void InitFixed(Vector3 anchor, PlacementOverride saved, Func<Tile, bool> validTile,
            Func<Vector3, float> floorHeight = null)
        {
            _anchor = anchor;
            _basePosition = transform.position;
            _baseRotation = transform.rotation;
            _validTile = validTile;
            _floorHeight = floorHeight;
            _saved = Copy(saved ?? new PlacementOverride());
            FixedEdit = Copy(_saved);
            ApplyFixed();
        }

        public bool TargetAllowed => _validTile == null || !FixedEdit.Moves || _validTile(FixedEdit.Move(new Tile(tileX, tileY)));

        public void MoveFixed(Vector2Int delta)
        {
            FixedEdit.Dx = delta.x;
            FixedEdit.Dy = delta.y;
            ApplyFixed();
        }

        public void RestoreFixed()
        {
            FixedEdit = Copy(_saved);
            ApplyFixed();
        }

        public void CommitFixed() => _saved = Copy(FixedEdit);

        public void ApplyFixed()
        {
            var position = _anchor + new Vector3(FixedEdit.Dx, 0f, -FixedEdit.Dy);
            if (_floorHeight != null) position.y = _floorHeight(position);
            var turn = Quaternion.Euler(0, FixedEdit.Yaw, 0);
            transform.SetPositionAndRotation(position + turn * ((_basePosition - _anchor) * FixedEdit.Scale), turn * _baseRotation);
            transform.localScale = originalScale * FixedEdit.Scale;
            gameObject.SetActive(!FixedEdit.Removed);
        }

        static PlacementOverride Copy(PlacementOverride edit) => new PlacementOverride
        {
            Dx = edit.Dx, Dy = edit.Dy, Yaw = edit.Yaw, Scale = edit.Scale, Removed = edit.Removed
        };

        /// <summary>지은 때부터 옮긴 칸 수 (x 오른쪽, y 앞쪽 = 세계 −z).</summary>
        public Vector2Int TileDelta
        {
            get
            {
                if (IsFixed) return new Vector2Int(FixedEdit.Dx, FixedEdit.Dy);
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
