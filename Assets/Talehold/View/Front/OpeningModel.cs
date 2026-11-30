using System.Collections.Generic;
using Talehold.Data;

namespace Talehold.View.Front
{
    /// <summary>오프닝 자막 그림 (22.4). 순수 C#: 문자열과 프로필만 읽는다.</summary>
    public static class OpeningModel
    {
        public const string KeyPrefix = "opening.";

        public sealed class Slide
        {
            public string Text;
            /// <summary>참이면 메뉴 뒤 디오라마 위에 자막, 거짓이면 어두운 바탕 (지도 그림이 들어오기 전).</summary>
            public bool Diorama;
            /// <summary>지도 덧그림 (22.4 지도 그림): plain·west·embers. 디오라마 장이면 null.</summary>
            public string Map;
            public float Seconds;
        }

        /// <summary>opening.1부터 문자열이 있는 만큼. 장마다 지도 덧그림은 openingMap.slides, 그 밖의 장(마지막)은 디오라마.</summary>
        public static List<Slide> Slides(GameData data)
        {
            var slides = new List<Slide>();
            var maps = data.Balance.Front.OpeningMap.Slides;
            for (int i = 1; data.Strings.Has(KeyPrefix + i); i++)
            {
                string map = i - 1 < maps.Count ? maps[i - 1] : null;
                slides.Add(new Slide { Text = data.Strings.Get(KeyPrefix + i), Seconds = data.Balance.Front.OpeningSlideSeconds, Map = map, Diorama = map == null });
            }
            return slides;
        }

        /// <summary>아직 본 적이 없으면 새 판에서 저절로 나온다 (22.4 구현 규칙).</summary>
        public static bool AutoPlay(PlayerProfile profile) => profile == null || !profile.openingSeen;
    }
}
