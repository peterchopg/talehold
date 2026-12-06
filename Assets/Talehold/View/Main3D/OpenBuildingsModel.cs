using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.View.Main3D
{
    /// <summary>열 건물 판정의 입력(15.2 3D 보기 규칙). 부트스트랩이 매 프레임 채운다. 장소가 없으면 null.</summary>
    public struct OpenBuildingsInput
    {
        /// <summary>배치 편집 중(09 9.0.12): 모든 건물을 연다.</summary>
        public bool Editing;
        /// <summary>배치 편집 때 열 건물 전부. 편집 중일 때만 읽는다.</summary>
        public IEnumerable<string> AllPlaces;
        /// <summary>고른 시설.</summary>
        public string SelectedFacility;
        /// <summary>시점 고정한 주민이 든 건물.</summary>
        public string FollowedPlace;
        /// <summary>고른 주민과 그 주민이 든 건물.</summary>
        public CharacterId? Selected;
        public string SelectedPlace;
        /// <summary>확대(0 가까이 ~ 1 멀리)와 실내가 열리는 확대(`interiorZoom`).</summary>
        public float Zoom01, InteriorZoom;
        /// <summary>화면 가운데 칸이 든 건물.</summary>
        public string CenterPlace;
        /// <summary>지난 프레임부터 흐른 실제 시간(초)과 고른 주민이 나간 뒤 열어 두는 시간(`openLingerSeconds`).</summary>
        public float DeltaSeconds, LingerSeconds;
    }

    /// <summary>
    /// 어느 건물이 열려야 하나(15.2 3D 보기 규칙). MonoBehaviour 밖의 순수 판정이라 EditMode에서 시험한다.
    /// 조건: 배치 편집 · 고른 시설 · 시점 고정한 주민의 건물 · 고른 주민의 건물(나간 뒤 여유) · 가까이에서 화면 가운데 칸의 건물.
    /// 결과 집합은 하나를 재사용한다(매 프레임 새 컬렉션을 만들지 않는다).
    /// </summary>
    public sealed class OpenBuildingsModel
    {
        readonly HashSet<string> _open = new HashSet<string>();
        CharacterId? _who;
        string _current, _lingerPlace;
        float _lingerLeft;

        /// <summary>마지막 판정의 열 건물. 다음 Update가 고쳐 쓴다.</summary>
        public HashSet<string> Open => _open;

        public HashSet<string> Update(in OpenBuildingsInput i)
        {
            _open.Clear();
            if (i.Editing && i.AllPlaces != null) _open.UnionWith(i.AllPlaces);
            if (i.SelectedFacility != null) _open.Add(i.SelectedFacility);
            if (i.FollowedPlace != null) _open.Add(i.FollowedPlace);
            UpdateSelected(i);
            if (i.Zoom01 <= i.InteriorZoom && i.CenterPlace != null) _open.Add(i.CenterPlace);
            return _open;
        }

        /// <summary>고른 주민의 건물. 나가면 여유 시간 동안 더 연다. 선택이 바뀌거나 풀리면 여유를 버린다.</summary>
        void UpdateSelected(in OpenBuildingsInput i)
        {
            if (i.Selected != _who) { _who = i.Selected; _current = null; _lingerPlace = null; _lingerLeft = 0f; }
            if (!_who.HasValue) return;
            if (_lingerPlace != null)
            {
                _lingerLeft -= i.DeltaSeconds;
                if (_lingerLeft <= 0f || _lingerPlace == i.SelectedPlace) _lingerPlace = null;
            }
            if (_current != null && _current != i.SelectedPlace && i.LingerSeconds > 0f)
            {
                _lingerPlace = _current;
                _lingerLeft = i.LingerSeconds;
            }
            _current = i.SelectedPlace;
            if (_current != null) _open.Add(_current);
            if (_lingerPlace != null) _open.Add(_lingerPlace);
        }
    }
}
