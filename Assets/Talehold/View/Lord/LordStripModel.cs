using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;

namespace Talehold.View.Lord
{
    /// <summary>띠의 "오늘의 자리" 한 칸: 자리(또는 아직 처리되지 않은 명령), 손님, 한 줄 글과 툴팁.</summary>
    public sealed class LordStripEntry
    {
        /// <summary>자리 ID. 보내는 중인 명령이면 null.</summary>
        public OccasionId? Occasion { get; }
        /// <summary>장소 시설 ID (누르면 카메라가 간다). 보내는 중이면 null.</summary>
        public string Place { get; }
        /// <summary>초상을 그릴 손님 (명단, CharacterId 순).</summary>
        public IReadOnlyList<CharacterId> Guests { get; }
        /// <summary>누르면 고를 손님 (자리를 뜨지 않은 첫 사람). 없으면 null.</summary>
        public CharacterId? Focus { get; }
        /// <summary>상태. 보내는 중이면 null.</summary>
        public OccasionStatus? Status { get; }
        /// <summary>"오늘 18시 · 모이는 중".</summary>
        public string Text { get; }
        public string Tip { get; }

        public LordStripEntry(OccasionId? occasion, string place, IReadOnlyList<CharacterId> guests, CharacterId? focus, OccasionStatus? status, string text, string tip)
        {
            Occasion = occasion;
            Place = place;
            Guests = guests;
            Focus = focus;
            Status = status;
            Text = text;
            Tip = tip;
        }

        public bool Pending => !Occasion.HasValue;
    }

    /// <summary>
    /// 성주의 하루 띠 (07 7.17): 짬 점, 오늘의 자리(둘까지), [식탁] 단추와 까닭. 순수 C#이고 Sim을 읽기만 한다.
    /// Update는 0.2초마다 불려도 되며, 정수 서명(Signature)이 바뀐 때만 글자와 목록을 다시 만든다.
    /// </summary>
    public sealed class LordStripModel
    {
        /// <summary>띠에 보이는 자리 수 (07 7.17 "둘까지": 그날 것과 다음 날 잡힌 것). 배치 상수다.</summary>
        public const int MaxEntries = 2;

        readonly List<LordStripEntry> _entries = new List<LordStripEntry>();
        bool _built;

        /// <summary>띠를 보이는가: 손잡이가 붙은 런이고 전투 단계가 아니다.</summary>
        public bool Visible { get; private set; }
        public int Attention { get; private set; }
        /// <summary>점 수 = balance lord.attentionMax.</summary>
        public int AttentionMax { get; private set; }
        public string AttentionLabel { get; private set; }
        public string AttentionTip { get; private set; }
        public IReadOnlyList<LordStripEntry> Entries => _entries;
        /// <summary>자리가 없을 때의 글 ("잡힌 자리 없음").</summary>
        public string EmptyText { get; private set; }
        public bool TableEnabled { get; private set; }
        /// <summary>[식탁]이 막힌 까닭 한 줄. 열 수 있으면 null.</summary>
        public string TableReason { get; private set; }
        /// <summary>막힌 까닭의 키 (Occasions.CheckOpen의 거절 키, 보내는 중이면 hud.lord.status.Pending). 열 수 있으면 null.</summary>
        public string TableReasonKey { get; private set; }
        /// <summary>[식탁]을 열 수 있을 때 단추 아래 한 줄: 잡을 날·시각 ("내일 18시 식탁을 잡는다"). 막혔으면 null.</summary>
        public string TableNext { get; private set; }
        public string TableLabel { get; private set; }
        public string TableTip { get; private set; }
        /// <summary>마지막으로 만든 내용의 서명.</summary>
        public int Signature { get; private set; }

        /// <summary>서명이 바뀌었으면 다시 만들고 true. pending은 보냈지만 아직 처리되지 않은 명령(없으면 null).</summary>
        public bool Update(World w, GameData data, HoldOccasionCommand pending = null)
        {
            int sig = ComputeSignature(w, data, pending);
            if (_built && sig == Signature) return false;
            Build(w, data, pending);
            Signature = sig;
            _built = true;
            return true;
        }

        /// <summary>
        /// 띠 내용을 정하는 값들의 정수 서명 (07 7.17). 할당하지 않는다: 단계, 짬, 날짜, 차리는 날, [식탁] 판정 키,
        /// 띠에 보이는 자리의 ID·상태·날·명단·뜬 사람, 보내는 중인 명령.
        /// </summary>
        public static int ComputeSignature(World w, GameData data, HoldOccasionCommand pending)
        {
            int h = LordReader.Seed;
            if (w == null || data == null) return h;
            var def = LordReader.Def(w, data);
            h = LordReader.Mix(h, def == null ? -1 : 1);
            h = LordReader.Mix(h, (int)w.Run.Phase);
            h = LordReader.Mix(h, w.Lord.Attention);
            h = LordReader.Mix(h, data.Balance.Lord.AttentionMax);
            h = LordReader.Mix(h, w.Clock.Day);
            if (def == null) return h;
            h = LordReader.Mix(h, Occasions.GatherDay(w, def));
            h = LordReader.Mix(h, BlocksTable(pending, def) ? null : Occasions.CheckOpen(w, def.Id));
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (!LordReader.OnStrip(w, data, r)) continue;
                h = LordReader.Mix(h, r.Id.Value);
                h = LordReader.Mix(h, (int)r.Status);
                h = LordReader.Mix(h, r.Day);
                for (int j = 0; j < r.Participants.Count; j++) h = LordReader.Mix(h, r.Participants[j].Value);
                h = LordReader.Mix(h, r.Left.Count);
            }
            if (pending != null)
            {
                h = LordReader.Mix(h, -pending.Sequence - 2);
                h = LordReader.Mix(h, pending.Kind);
                h = LordReader.Mix(h, pending.Option);
                for (int j = 0; j < pending.Participants.Count; j++) h = LordReader.Mix(h, pending.Participants[j].Value);
            }
            return h;
        }

        void Build(World w, GameData data, HoldOccasionCommand pending)
        {
            var s = data.Strings;
            var def = LordReader.Def(w, data);
            _entries.Clear();
            Visible = def != null && w.Run.Phase != RunPhase.Battle;
            Attention = w.Lord.Attention;
            AttentionMax = data.Balance.Lord.AttentionMax;
            AttentionLabel = s.Get("hud.lord.attention");
            AttentionTip = s.Get("hud.lord.attention.tip", Attention.ToString(), AttentionMax.ToString(),
                data.Balance.Lord.AttentionHour.ToString(), data.Balance.Lord.AttentionPerDay.ToString());
            EmptyText = s.Get("hud.lord.none");
            TableLabel = s.Get("hud.lord.table");
            if (def == null)
            {
                TableEnabled = false;
                TableReason = TableReasonKey = TableNext = null;
                TableTip = null;
                return;
            }
            TableTip = s.Get("hud.lord.table.tip", def.MinParticipants.ToString(), def.MaxParticipants.ToString());

            // 오늘의 자리: 띠에 보이는 자리 가운데 뒤의 것(최근에 잡은 것)부터 둘까지, 보내는 중인 명령이 있으면 그것이 한 칸
            var shown = new List<OccasionRecord>();
            foreach (var r in w.Occasions.All)
                if (LordReader.OnStrip(w, data, r)) shown.Add(r);
            int room = MaxEntries - (pending != null ? 1 : 0);
            for (int i = System.Math.Max(0, shown.Count - room); i < shown.Count; i++)
            {
                var r = shown[i];
                var rdef = w.Occasions.Def(r.Kind);
                var (text, tip) = EntryText(data, w, rdef, r.Option, r.Day, StatusText(data, r.Kind, r.Status.ToString()), r.Participants);
                _entries.Add(new LordStripEntry(r.Id, r.Place, new List<CharacterId>(r.Participants), LordReader.FirstGuest(r), r.Status, text, tip));
            }
            if (pending != null)
            {
                var guests = new List<CharacterId>(pending.Participants);
                guests.Sort((a, b) => a.Value.CompareTo(b.Value));
                var pdef = w.Occasions.Def(pending.Kind) ?? def;
                var (text, tip) = EntryText(data, w, pdef, pending.Option, Occasions.GatherDay(w, pdef), s.Get("hud.lord.status.Pending"), guests);
                _entries.Add(new LordStripEntry(null, null, guests, null, null, text, tip));
            }

            // [식탁]: 사람과 상관없는 판정(Occasions.CheckOpen). 같은 종류의 명령을 보내는 중이면 결과를 기다린다.
            string key = BlocksTable(pending, def) ? "hud.lord.status.Pending" : Occasions.CheckOpen(w, def.Id);
            TableEnabled = key == null;
            TableReasonKey = key;
            TableReason = key == null ? null : ReasonText(w, data, def, key);
            // 열 수 있으면 단추 아래에 잡을 날·시각 (끝난 자리가 남아 있어도 다음 식탁이 언제인지 읽힌다)
            TableNext = key == null ? s.Get("hud.lord.table.next", LordReader.WhenText(data, w, Occasions.GatherDay(w, def), def.Gather.Hour)) : null;
        }

        /// <summary>보내는 중인 명령이 [식탁]을 막는가: 그 종류 자리의 명령일 때만(부름을 보내는 중에도 식탁은 열린다).</summary>
        static bool BlocksTable(HoldOccasionCommand pending, OccasionDef def) => pending != null && pending.Kind == def.Id;

        /// <summary>
        /// 상태 낱말 (07 7.17): 종류마다 낱말이 있으면(hud.lord.status.{종류}.{상태}, 부름의 "성으로 오는 중") 그것을, 없으면 hud.lord.status.{상태}.
        /// 종류로 갈래를 나누지 않고 문자열 표만 본다.
        /// </summary>
        static string StatusText(GameData data, string kind, string status)
        {
            string byKind = "hud.lord.status." + kind + "." + status;
            return data.Strings.Has(byKind) ? data.Strings.Get(byKind) : data.Strings.Get("hud.lord.status." + status);
        }

        /// <summary>
        /// 자리 한 칸의 글과 툴팁 (07 7.17). 정해진 시각에 모이는 자리(식탁)는 "오늘 18시 · 잡힘", 부르면 바로 오는 자리(부름, gather.when now)는
        /// "이야기를 듣는다 · 성으로 오는 중"(갈래 이름, 갈래가 없으면 종류 이름). 툴팁은 손님 이름을 앞에 둔다.
        /// </summary>
        static (string text, string tip) EntryText(GameData data, World w, OccasionDef def, string option, int day, string status, IReadOnlyList<CharacterId> guests)
        {
            var s = data.Strings;
            string names = LordReader.Names(data, w, guests);
            if (def != null && def.Gather.When != OccasionWhen.Hour)
            {
                string label = option != null ? AudiencePanelModel.OptionLabel(data, def, option)
                    : s.Has(def.LabelKey) ? s.Get(def.LabelKey) : def.Id;
                return (s.Get("hud.lord.entry.now", label, status), s.Get("hud.lord.entry.now.tip", names, label, status));
            }
            string when = LordReader.WhenText(data, w, day, def?.Gather.Hour ?? 0);
            return (s.Get("hud.lord.entry", when, status), s.Get("hud.lord.entry.tip", names, when, status));
        }

        /// <summary>[식탁]이 막힌 까닭 한 줄 (07 7.17): 단계 밖, 그날 식탁이 이미 잡힘, 그 밖은 거절 키 문구.</summary>
        static string ReasonText(World w, GameData data, OccasionDef def, string key)
        {
            var s = data.Strings;
            if (key == "err.wrong_phase") return s.Get("hud.lord.table.not_now");
            if (key == "err.occasion_place")
            {
                int day = Occasions.GatherDay(w, def);
                foreach (var r in w.Occasions.All)
                    if (r.Kind == def.Id && r.Day == day && r.Status != OccasionStatus.Cancelled)
                        return s.Get(day == w.Clock.Day ? "hud.lord.table.booked.today" : "hud.lord.table.booked.tomorrow");
            }
            return LordReader.Text(data, key);
        }
    }
}
