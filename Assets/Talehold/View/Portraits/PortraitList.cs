using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.View.Portraits
{
    [Flags]
    public enum PortraitWarnings
    {
        None = 0,
        /// <summary>붕괴 징후: 스트레스 ≥ warnStress.</summary>
        Stress = 1,
        /// <summary>밀린 급여가 있다.</summary>
        Arrears = 2,
        /// <summary>성 밖(Away).</summary>
        Away = 4,
    }

    /// <summary>초상화 한 줄.</summary>
    public sealed class PortraitRow
    {
        public CharacterId Id { get; internal set; }
        public string Name { get; internal set; }
        /// <summary>EmotionIds 중 하나.</summary>
        public string Emotion { get; internal set; }
        public PortraitWarnings Warnings { get; internal set; }

        public string Label(Talehold.Data.Text.Strings s) => s.Get("portrait.row", Name, s.Get("emotion." + Emotion));

        /// <summary>경고 이름들. 없으면 빈 목록.</summary>
        public IEnumerable<string> WarningLabels(Talehold.Data.Text.Strings s)
        {
            if ((Warnings & PortraitWarnings.Stress) != 0) yield return s.Get("portrait.warn.stress");
            if ((Warnings & PortraitWarnings.Arrears) != 0) yield return s.Get("portrait.warn.arrears");
            if ((Warnings & PortraitWarnings.Away) != 0) yield return s.Get("portrait.warn.away");
        }
    }

    /// <summary>
    /// 초상화 목록 (07 7.3 구현 규칙). 순수 C#. Sim 상태를 읽기만 한다.
    /// </summary>
    public static class PortraitList
    {
        public static List<PortraitRow> Build(World world, GameData data)
        {
            var b = data.Balance.Portraits;
            var angry = AngryCharacters(world, data, (long)(b.AngerHours * SimClock.MinutesPerHour));
            var rows = new List<PortraitRow>();
            foreach (var c in world.Characters.All
                         .Where(c => c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away)
                         .OrderBy(c => c.Id.Value))
            {
                rows.Add(new PortraitRow
                {
                    Id = c.Id,
                    Name = c.Name,
                    Emotion = EmotionOf(c, data, angry.Contains(c.Id)),
                    Warnings = WarningsOf(world, c, b),
                });
            }
            return rows;
        }

        /// <summary>03 3.9 "감정 표시": 위에서부터 처음 맞는 것. 공포는 전투(06)와 함께.</summary>
        public static string EmotionOf(Character c, GameData data, bool angry)
        {
            var b = data.Balance.Portraits;
            if (angry) return EmotionIds.Anger;
            var items = c.MoodFactors.Items; // 화면 갱신마다 부른다: 할당 없이 찾는다
            for (int i = 0; i < items.Count; i++)
                for (int k = 0; k < data.MoodFactors.Count; k++)
                    if (data.MoodFactors[k].Id == items[i].DefId) { if (data.MoodFactors[k].Emotion == EmotionIds.Sorrow) return EmotionIds.Sorrow; break; }
            if (c.Stress >= b.AnxietyStress) return EmotionIds.Anxiety;
            if (c.Mood >= b.JoyMood) return EmotionIds.Joy;
            return EmotionIds.Calm;
        }

        public static PortraitWarnings WarningsOf(World world, Character c, PortraitsBalance b)
        {
            var w = PortraitWarnings.None;
            if (c.Stress >= b.WarnStress) w |= PortraitWarnings.Stress;
            if (world.Economy != null && world.Economy.Arrears.Any(a => a.Who == c.Id && a.Amount > 0)) w |= PortraitWarnings.Arrears;
            if (c.Status == CharacterStatus.Away) w |= PortraitWarnings.Away;
            return w;
        }

        /// <summary>최근 window분 안에 emotion "anger" 상호작용 사실의 관련 캐릭터.</summary>
        public static HashSet<CharacterId> AngryCharacters(World world, GameData data, long window)
        {
            var angerKinds = new HashSet<string>(data.Interactions.Where(x => x.Emotion == EmotionIds.Anger).Select(x => x.Id));
            var result = new HashSet<CharacterId>();
            long since = world.Clock.Tick - window;
            foreach (var list in new[] { world.Log.Volatile, world.Log.Permanent })
            {
                foreach (var e in list) // 승격된 사실은 틱 순이 아닐 수 있어 끝까지 본다
                {
                    if (e.Tick < since || e.Type != LogType.Interaction || !angerKinds.Contains(e.SubType)) continue;
                    foreach (var a in e.Actors) result.Add(a);
                }
            }
            return result;
        }

        /// <summary>Tab: current 다음(ID 순, 끝에서 처음으로)의 경고가 있는 주민. 없으면 null.</summary>
        public static CharacterId? NextWithWarning(IReadOnlyList<PortraitRow> rows, CharacterId? current)
        {
            if (rows.Count == 0) return null;
            int start = current.HasValue ? IndexOf(rows, current.Value) : -1;
            for (int step = 1; step <= rows.Count; step++)
            {
                var row = rows[((start + step) % rows.Count + rows.Count) % rows.Count];
                if (row.Warnings != PortraitWarnings.None) return row.Id;
            }
            return null;
        }

        static int IndexOf(IReadOnlyList<PortraitRow> rows, CharacterId id)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Id == id) return i;
            return -1;
        }
    }
}
