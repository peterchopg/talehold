using System.Collections.Generic;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.View.Front;

namespace Talehold.View.Lord
{
    /// <summary>시작 사연 한 줄 (03 3.4 Backstory 사실): 두 사람과 그 사실 문장.</summary>
    public sealed class BackstoryLine
    {
        public CharacterId A { get; }
        public CharacterId B { get; }
        public string Text { get; }

        public BackstoryLine(CharacterId a, CharacterId b, string text)
        {
            A = a;
            B = b;
            Text = text;
        }

        public bool Is(CharacterId x, CharacterId y) => (A == x && B == y) || (A == y && B == x);
    }

    /// <summary>
    /// 성주의 하루 띠와 손님 고르기판이 Sim을 읽는 곳 (07 7.17). 순수 C#이고 읽기만 한다.
    /// 판정·셈은 Sim 질의(Occasions.Check·CheckOpen·Quote·UnavailableReason·AtDailyLimit·HostilePair)를 그대로 부르고 다시 계산하지 않는다.
    /// </summary>
    public static class LordReader
    {
        /// <summary>이름을 잇는 기호 (24.12 예문 "가론·미라·브론"). Sim 명령 문장(Occasions.NameSeparator)과 같은 기호라야 피드와 띠의 이름 줄이 같다.</summary>
        public const string NameSeparator = "·";

        /// <summary>화면이 여는 자리 종류 (balance.json hud.lord.occasion). 손잡이가 붙지 않은 런이면 null.</summary>
        public static OccasionDef Def(World w, GameData data) =>
            w?.Occasions == null || data?.Balance?.Hud?.Lord == null ? null : w.Occasions.Def(data.Balance.Hud.Lord.Occasion);

        /// <summary>
        /// 이 사람이 지금 그 자리에 올 수 없는 까닭의 문자열 키, 올 수 있으면 null (07 7.17 초상 칸).
        /// 24.4 5번(Occasions.UnavailableReason) 다음 6번(Occasions.AtDailyLimit → OccasionWhy.DailyLimit) 차례.
        /// </summary>
        public static string PersonReason(World w, OccasionDef def, Character c)
        {
            string why = Occasions.UnavailableReason(w, def, c);
            if (why != null) return why;
            return Occasions.AtDailyLimit(w, def, c.Id, Occasions.GatherDay(w, def)) ? OccasionWhy.DailyLimit : null;
        }

        /// <summary>판·띠에서 쓰는 화면 문구를 먼저 찾는 접두 (07 7.17): Sim 키 앞에 붙인 키가 있으면 그 문구를 쓴다.</summary>
        public const string ViewPrefix = "lord.pick.";

        /// <summary>
        /// Sim이 준 키(err.*·occasion.why.*)의 화면 문구 (07 7.17). 판의 좁은 칸·평서체에 맞춘 화면 문구(lord.pick.{키})가 있으면 그것을,
        /// 없으면 Sim 키의 문구를 쓴다. 키로 갈래를 나누지 않고 문자열 표만 본다.
        /// </summary>
        public static string Text(GameData data, string key, params string[] args)
        {
            var s = data.Strings;
            string view = key == null ? null : ViewPrefix + key;
            return view != null && s.Has(view) ? s.Get(view, args) : s.Get(key, args);
        }

        /// <summary>찾지 못한 주민의 이름 자리 (lord.pick.unknown).</summary>
        public static string Unknown(GameData data) => data.Strings.Get("lord.pick.unknown");

        /// <summary>"오늘 18시" / "내일 18시" / "3일 18시".</summary>
        public static string WhenText(GameData data, World w, int day, int hour)
        {
            var s = data.Strings;
            string h = hour.ToString();
            if (day == w.Clock.Day) return s.Get("hud.lord.when.today", h);
            if (day == w.Clock.Day + 1) return s.Get("hud.lord.when.tomorrow", h);
            return s.Get("hud.lord.when.day", day.ToString(), h);
        }

        /// <summary>이름을 "·"로 잇는다. 없는 사람은 lord.pick.unknown.</summary>
        public static string Names(GameData data, World w, IReadOnlyList<CharacterId> ids)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(NameSeparator);
                sb.Append(w.Characters.Get(ids[i])?.Name ?? Unknown(data));
            }
            return sb.ToString();
        }

        /// <summary>관계 라벨 이름 (relation.label.*). 라벨이 없으면 "보통 사이"(relation.label.none).</summary>
        public static string LabelName(GameData data, string label) =>
            data.Strings.Get(label == null ? "relation.label.none" : "relation.label." + label);

        /// <summary>
        /// 띠에 보이는 자리인가 (07 7.17): 접힌 자리는 빼고, 끝난 자리는 다음 날 hud.lord.doneClearHour시 전까지만.
        /// </summary>
        public static bool OnStrip(World w, GameData data, OccasionRecord r)
        {
            if (r.Status == OccasionStatus.Cancelled) return false;
            if (r.Status != OccasionStatus.Done) return true;
            // 차리는 날 d의 다음 날 clear시 = 틱 d × 하루 + clear × 60 (1일 0시가 틱 0)
            long clear = (long)r.Day * SimClock.MinutesPerDay + (long)data.Balance.Hud.Lord.DoneClearHour * SimClock.MinutesPerHour;
            return w.Clock.Tick < clear;
        }

        /// <summary>자리에서 먼저 볼 손님: 명단 가운데 자리를 뜨지 않은 첫 사람(CharacterId 순). 없으면 명단 첫 사람, 그것도 없으면 null.</summary>
        public static CharacterId? FirstGuest(OccasionRecord r)
        {
            for (int i = 0; i < r.Participants.Count; i++)
            {
                var id = r.Participants[i];
                bool left = false;
                for (int j = 0; j < r.Left.Count; j++) if (r.Left[j] == id) left = true;
                if (!left) return id;
            }
            return r.Participants.Count > 0 ? r.Participants[0] : (CharacterId?)null;
        }

        /// <summary>
        /// 시작 사연 (03 3.4, 05 5.2 시작 템플릿): Backstory 사실을 ID 순으로 모아 문장으로 바꾼다. 손님 고르기판을 열 때 한 번만 부른다(7.17).
        /// </summary>
        public static List<BackstoryLine> Backstories(World w, GameData data)
        {
            var found = new List<LogEntry>();
            Collect(w.Log.Permanent, found);
            Collect(w.Log.Volatile, found);
            found.Sort((x, y) => x.Id.Value.CompareTo(y.Id.Value));
            var lines = new List<BackstoryLine>(found.Count);
            foreach (var e in found)
                lines.Add(new BackstoryLine(e.Actors[0], e.Actors[1], e.TextKey == null ? null : data.Strings.Get(e.TextKey, e.TextArgs)));
            return lines;
        }

        static void Collect(IEnumerable<LogEntry> entries, List<LogEntry> into)
        {
            foreach (var e in entries)
                if (e.SubType == RunSetupModel.BackstoryKind && e.Actors != null && e.Actors.Count >= 2) into.Add(e);
        }

        /// <summary>정수 서명에 값을 섞는다 (FNV-1a 꼴). 할당하지 않는다.</summary>
        public static int Mix(int h, int v)
        {
            unchecked { return (h ^ v) * 16777619; }
        }

        /// <summary>문자열을 서명에 섞는다. 실행마다 같은 값이 나오는 글자 셈이고 할당하지 않는다. null은 −1.</summary>
        public static int Mix(int h, string s)
        {
            if (s == null) return Mix(h, -1);
            for (int i = 0; i < s.Length; i++) h = Mix(h, s[i]);
            return Mix(h, s.Length);
        }

        public const int Seed = unchecked((int)2166136261);
    }
}
