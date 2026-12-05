using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Lord;

namespace Talehold.Sim.Run
{
    /// <summary>
    /// 손잡이 봇 "늘 다 씀" (24.15 lever_all, 08 8.9). 기본 봇을 안에 두고 그 뒤에 더한다(basic의 뜻은 그대로).
    /// 생활 단계의 짬이 찬 뒤 1분(lord.attentionHour:01)에, 짬이 있는 동안 balance.json headless.leverAll.occasions 차례대로 자리를 연다.
    /// 손님이 최소 인원에 못 미치면 그날 차릴 수 있는 동안 매 정시 :01에 다시 본다.
    /// 손님은 목표 없이 돌아가며 고른다: 올 수 있는 주민을 CharacterId 순으로 늘어놓고 지난번 고른 마지막 사람 다음부터 최대 인원.
    /// 술 갈래는 Occasions.Check가 받을 때만 쓴다. 무작위를 쓰지 않는다. 돌림의 자리는 봇 안에 둔다(세계 상태가 아니다).
    /// 헤드리스 전용이다. 게임 화면의 자동 진행에 쓰지 않는다.
    /// </summary>
    public sealed class LeverAllBot : IBot
    {
        public const string BotName = "lever_all";
        /// <summary>술 갈래 ID (24.5). 봇의 운영 방침이다: 정의에 이 갈래가 없으면 갈래 없이만 묻는다.</summary>
        public const string DrinkOption = "drink";
        /// <summary>손님이 최소 인원에 못 미쳐 보내지 않은 까닭 키 (지표 occ_bot_skip_*).</summary>
        public const string BelowMinSkip = "below_min";

        /// <summary>안쪽 봇 (실제 런은 BasicBot). 먼저 부른다.</summary>
        readonly IBot _inner;
        readonly IReadOnlyList<string> _order;
        /// <summary>종류별로 묻는 갈래의 차례 (headless.leverAll.options, 24.15 부름은 reward → listen).</summary>
        readonly IReadOnlyDictionary<string, List<string>> _options;
        readonly int _decisionMinute;
        /// <summary>돌림의 자리: 지난번 고른 마지막 사람의 CharacterId 값. 아직 없으면 0.</summary>
        int _last;
        /// <summary>그날 보냈거나 Check가 거절한 종류. 날이 바뀌면 비운다(봇 안의 값, 세계 상태가 아니다).</summary>
        readonly HashSet<string> _doneToday = new HashSet<string>(System.StringComparer.Ordinal);
        int _day = -1;
        readonly List<Character> _candidates = new List<Character>();

        /// <summary>Check 거절·손님 모자람으로 보내지 않은 수, 까닭 키별 (지표 occ_bot_skip_*).</summary>
        public SortedDictionary<string, int> Skips { get; } = new SortedDictionary<string, int>(System.StringComparer.Ordinal);

        public string Name => BotName;

        public LeverAllBot(GameData data) : this(data, new BasicBot(data)) { }

        /// <summary>안쪽 봇을 바꿔 끼운다(시험: 직무·짓기 정의 없이 자리만 본다).</summary>
        internal LeverAllBot(GameData data, IBot inner)
        {
            _inner = inner;
            _order = data.Balance.Headless?.LeverAll?.Occasions ?? new List<string>();
            _options = data.Balance.Headless?.LeverAll?.Options ?? new Dictionary<string, List<string>>();
            _decisionMinute = data.Balance.Lord.AttentionHour * SimClock.MinutesPerHour + 1;
        }

        public void BeforeTick(World world)
        {
            _inner.BeforeTick(world);
            if (world.Run.Phase != RunPhase.Life) return;
            int minute = world.Clock.MinuteOfDay;
            if (minute < _decisionMinute || minute % SimClock.MinutesPerHour != _decisionMinute % SimClock.MinutesPerHour) return;
            if (world.Clock.Day != _day) { _day = world.Clock.Day; _doneToday.Clear(); }
            int budget = world.Lord.Attention;
            // 한 종류는 하루 한 번만 보낸다(명령은 다음 틱에 처리되므로 같은 틱에 또 물으면 판정이 아직 잡히지 않은 자리를 보지 못한다).
            // Check가 거절하면 그날 다시 묻지 않는다. 손님이 최소 인원에 못 미치면(06:01에는 대개 자고 있다) 다음 정시 :01에 다시 본다.
            foreach (var kind in _order)
            {
                var def = world.Occasions.Def(kind);
                if (def == null || _doneToday.Contains(kind) || budget < def.Attention) continue;
                if (Occasions.GatherDay(world, def) != world.Clock.Day) continue; // 그날 차릴 수 있을 때만 (모이는 시각이 지나면 다음 날로 넘어간다)
                var guests = PickGuests(world, def);
                if (guests.Count < def.MinParticipants) { Count(BelowMinSkip); continue; }
                _doneToday.Add(kind);
                var command = Choose(world, def, guests, out string why);
                if (command == null) { Count(why); continue; }
                world.Enqueue(command);
                budget -= def.Attention;
                _last = guests[guests.Count - 1].Value;
            }
        }

        /// <summary>
        /// 보낼 명령 (24.15). 그 종류에 정한 갈래 차례(headless.leverAll.options, 부름은 reward → listen)가 있으면 차례대로 묻고
        /// Check가 받는 첫 갈래를 연다(인용이 필요하면 가장 최근 후보). 모두 거절이면 열지 않는다(목록 밖 갈래로 바꾸지 않는다).
        /// 정한 차례가 없으면 술 갈래 → 갈래 없이 묻는다. 갈래가 꼭 필요한 종류(optionRequired)인데 정한 차례가 없으면
        /// Check가 받는 첫 갈래를 정의 차례로 고른다(무작위 없음). 받을 명령이 없으면 null과 마지막 거절 키.
        /// </summary>
        HoldOccasionCommand Choose(World world, OccasionDef def, List<CharacterId> guests, out string why)
        {
            why = null;
            if (_options.TryGetValue(def.Id, out var order) && order != null && order.Count > 0)
            {
                foreach (var id in order)
                {
                    if (!(def.Option(id) is OccasionOptionDef o)) continue;
                    var cmd = Command(world, def, o, guests);
                    if ((why = Occasions.Check(world, cmd)) == null) return cmd;
                }
                return null; // 정한 차례가 모두 거절됐다: 목록 밖 갈래로 바꾸지 않는다(그 설정만의 값을 잰다)
            }
            if (def.Option(DrinkOption) != null)
            {
                var drink = new HoldOccasionCommand(def.Id, guests, option: DrinkOption);
                if (Occasions.Check(world, drink) == null) return drink;
            }
            if (!def.OptionRequired)
            {
                var plain = new HoldOccasionCommand(def.Id, guests);
                return (why = Occasions.Check(world, plain)) == null ? plain : null;
            }
            foreach (var o in def.Options)
            {
                var cmd = Command(world, def, o, guests);
                if ((why = Occasions.Check(world, cmd)) == null) return cmd;
            }
            return null;
        }

        /// <summary>갈래 o로 묻는 명령. 인용이 필요하면 첫 손님의 가장 최근 인용 후보를 담는다.</summary>
        static HoldOccasionCommand Command(World world, OccasionDef def, OccasionOptionDef o, List<CharacterId> guests)
        {
            EntryId cite = default;
            if (o.NeedsCite && guests.Count > 0)
            {
                var candidates = Occasions.CiteCandidates(world, def, o, guests[0]);
                if (candidates.Count > 0) cite = candidates[0].Id;
            }
            return new HoldOccasionCommand(def.Id, guests, option: o.Id, cite: cite);
        }

        /// <summary>
        /// 돌림으로 고른 손님 (24.15): 올 수 있는(UnavailableReason 없음, 그날 하루 상한 아님) 주민을 CharacterId 순으로 늘어놓고,
        /// 지난번 마지막 사람 다음부터 최대 인원만큼. 끝에 닿으면 처음으로 돈다. 고른 차례대로 돌려준다.
        /// </summary>
        List<CharacterId> PickGuests(World world, OccasionDef def)
        {
            _candidates.Clear();
            int day = Occasions.GatherDay(world, def);
            foreach (var c in world.Characters.All)
                if (Occasions.UnavailableReason(world, def, c) == null && !Occasions.AtDailyLimit(world, def, c.Id, day)
                    && Occasions.SlotOpen(world, def, c)) _candidates.Add(c); // 부를 수 있는 일과 칸 (24.6 gather.slots)
            _candidates.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            int start = 0;
            while (start < _candidates.Count && _candidates[start].Id.Value <= _last) start++;
            var picked = new List<CharacterId>();
            for (int k = 0; k < _candidates.Count && picked.Count < def.MaxParticipants; k++)
                picked.Add(_candidates[(start + k) % _candidates.Count].Id);
            return picked;
        }

        void Count(string key) => Skips[key] = (Skips.TryGetValue(key, out var v) ? v : 0) + 1;
    }
}
