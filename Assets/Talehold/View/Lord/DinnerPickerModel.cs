using System.Collections.Generic;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Lord;

namespace Talehold.View.Lord
{
    /// <summary>손님 고르기판의 초상 칸 하나 (07 7.17).</summary>
    public sealed class DinnerCandidate
    {
        public CharacterId Id { get; }
        public string Name { get; }
        /// <summary>이름 아래 줄: 올 수 있으면 직무 이름, 없으면 까닭 한 줄.</summary>
        public string Sub { get; }
        /// <summary>올 수 없는 까닭의 키 (OccasionWhy). 올 수 있으면 null.</summary>
        public string ReasonKey { get; }
        public bool Picked { get; }

        public DinnerCandidate(CharacterId id, string name, string sub, string reasonKey, bool picked)
        {
            Id = id;
            Name = name;
            Sub = sub;
            ReasonKey = reasonKey;
            Picked = picked;
        }

        public bool Available => ReasonKey == null;
    }

    /// <summary>고른 쌍 하나의 사이 줄 (07 7.17 사실 칸): 라벨 문장, 그 쌍의 시작 사연 문장(없으면 null), 앙숙 여부.</summary>
    public sealed class DinnerPairLine
    {
        public CharacterId A { get; }
        public CharacterId B { get; }
        public string Text { get; }
        public string Backstory { get; }
        public bool Hostile { get; }

        public DinnerPairLine(CharacterId a, CharacterId b, string text, string backstory, bool hostile)
        {
            A = a;
            B = b;
            Text = text;
            Backstory = backstory;
            Hostile = hostile;
        }
    }

    /// <summary>드는 것 한 토막: 글과 모자람 (모자라면 붉게).</summary>
    public readonly struct DinnerCostPart
    {
        public readonly string Text;
        public readonly bool Short;

        public DinnerCostPart(string text, bool isShort)
        {
            Text = text;
            Short = isShort;
        }
    }

    /// <summary>보낸 명령의 결과.</summary>
    public enum DinnerSent { None, Waiting, Accepted, Rejected }

    /// <summary>
    /// 식탁 손님 고르기판 (07 7.17). 순수 C#이고 Sim을 읽기만 한다. 상태는 HoldOccasion 명령으로만 바꾼다(Submit).
    /// 고르기·사실·예상·[차린다] 판정을 만든다. 판정과 셈은 Sim 질의를 그대로 쓴다(Occasions.Check·Quote·HostilePair, LordReader.PersonReason).
    /// </summary>
    public sealed class DinnerPickerModel
    {
        readonly List<CharacterId> _picked = new List<CharacterId>();
        readonly List<DinnerCandidate> _candidates = new List<DinnerCandidate>();
        readonly List<DinnerPairLine> _pairs = new List<DinnerPairLine>();
        readonly List<DinnerCostPart> _cost = new List<DinnerCostPart>();
        readonly List<string> _expect = new List<string>();
        List<BackstoryLine> _backstories = new List<BackstoryLine>();
        string _rejectedKey;
        string _dropped;
        bool _built;
        World _sentWorld;

        public OccasionDef Def { get; private set; }
        public int Min { get; private set; }
        public int Max { get; private set; }
        public IReadOnlyList<DinnerCandidate> Candidates => _candidates;
        /// <summary>고른 사람, CharacterId 순.</summary>
        public IReadOnlyList<CharacterId> Picked => _picked;
        /// <summary>안내 줄과 그것이 붉은가 (상한 넘김·거절).</summary>
        public string Guide { get; private set; }
        public bool GuideBad { get; private set; }
        /// <summary>상한을 넘겨 눌렀다. 패널이 잠시 뒤 ClearFull로 끈다(07 7.17 1.2초).</summary>
        public bool FullAlert { get; private set; }
        public string Who { get; private set; }
        public string When { get; private set; }
        public IReadOnlyList<DinnerCostPart> Cost => _cost;
        /// <summary>Sim 셈 (Occasions.Quote). 미리보기 시험이 판정과 맞춰 본다.</summary>
        public OccasionQuote Quote { get; private set; }
        public IReadOnlyList<DinnerPairLine> Pairs => _pairs;
        public IReadOnlyList<string> Expectations => _expect;
        public bool CanSubmit { get; private set; }
        /// <summary>[차린다]가 막힌 까닭 키 (Occasions.Check의 거절 키). 눌리면 null.</summary>
        public string SubmitReasonKey { get; private set; }
        public string SubmitReason { get; private set; }
        /// <summary>보냈지만 결과를 아직 읽지 않은 명령. 없으면 null.</summary>
        public HoldOccasionCommand Sent { get; private set; }
        /// <summary>마지막으로 만든 내용의 서명.</summary>
        public int Signature { get; private set; }

        /// <summary>
        /// 판을 연다: 고른 사람을 비우고(keep이 있으면 그 사람들로), 시작 사연을 한 번 훑고, 내용을 만든다.
        /// rejectedKey는 보낸 명령이 거절됐을 때 그 키(안내 줄에 붉게).
        /// </summary>
        public void Open(World w, GameData data, IEnumerable<CharacterId> keep = null, string rejectedKey = null)
        {
            Def = LordReader.Def(w, data);
            Min = Def?.MinParticipants ?? 0;
            Max = Def?.MaxParticipants ?? 0;
            _picked.Clear();
            if (keep != null) foreach (var id in keep) if (!_picked.Contains(id)) _picked.Add(id);
            _picked.Sort((a, b) => a.Value.CompareTo(b.Value));
            _backstories = LordReader.Backstories(w, data);
            _rejectedKey = rejectedKey;
            _dropped = null;
            FullAlert = false;
            _built = false;
            Refresh(w, data);
        }

        /// <summary>
        /// 누름: 고른 사람이면 빼고, 아니면 더한다. 올 수 없는 사람·상한을 넘는 누름은 무시한다(넘김은 FullAlert를 켠다).
        /// 바뀌었으면 true.
        /// </summary>
        public bool Toggle(World w, GameData data, CharacterId id)
        {
            if (Def == null) return false;
            int at = _picked.IndexOf(id);
            if (at >= 0) _picked.RemoveAt(at);
            else
            {
                var c = w.Characters.Get(id);
                if (c == null || LordReader.PersonReason(w, Def, c) != null) return false;
                if (_picked.Count >= Max)
                {
                    FullAlert = true;
                    _built = false;
                    Refresh(w, data);
                    return false;
                }
                _picked.Add(id);
                _picked.Sort((a, b) => a.Value.CompareTo(b.Value));
            }
            FullAlert = false;
            _rejectedKey = null;
            _dropped = null;
            _built = false;
            Refresh(w, data);
            return true;
        }

        /// <summary>상한 알림을 끈다 (패널이 1.2초 뒤에 부른다).</summary>
        public void ClearFull(World w, GameData data)
        {
            if (!FullAlert) return;
            FullAlert = false;
            _built = false;
            Refresh(w, data);
        }

        /// <summary>
        /// 세계가 바뀌었는지 보고(누가 잠듦·하루 상한·식량), 고른 사람 가운데 못 오게 된 사람을 뺀다. 내용이 바뀌었으면 true.
        /// 서명 셈은 할당하지 않는다.
        /// </summary>
        public bool Refresh(World w, GameData data)
        {
            if (Def != null)
            {
                StringBuilder dropped = null;
                for (int i = _picked.Count - 1; i >= 0; i--)
                {
                    var c = w.Characters.Get(_picked[i]);
                    if (c != null && LordReader.PersonReason(w, Def, c) == null) continue;
                    if (dropped == null) dropped = new StringBuilder();
                    else dropped.Insert(0, LordReader.NameSeparator);
                    dropped.Insert(0, c?.Name ?? LordReader.Unknown(data));
                    _picked.RemoveAt(i);
                }
                if (dropped != null)
                {
                    _dropped = dropped.ToString();
                    _built = false;
                }
            }
            int sig = ComputeSignature(w, data);
            if (_built && sig == Signature) return false;
            Build(w, data);
            Signature = sig;
            _built = true;
            return true;
        }

        /// <summary>판 내용을 정하는 값들의 정수 서명. 할당하지 않는다.</summary>
        int ComputeSignature(World w, GameData data)
        {
            int h = LordReader.Seed;
            if (Def == null) return h;
            h = LordReader.Mix(h, (int)w.Run.Phase);
            h = LordReader.Mix(h, w.Clock.Day);
            h = LordReader.Mix(h, Occasions.GatherDay(w, Def));
            h = LordReader.Mix(h, w.Lord.Attention);
            var eco = w.Economy;
            if (eco != null)
            {
                h = LordReader.Mix(h, eco.Stockpile.Food);
                h = LordReader.Mix(h, eco.Market.Stock(ItemIds.Food));
                h = LordReader.Mix(h, eco.Treasury.Balance);
                h = LordReader.Mix(h, eco.Price(w, ItemIds.Food));
            }
            var all = w.Occasions.All;
            h = LordReader.Mix(h, all.Count);
            for (int i = 0; i < all.Count; i++) h = LordReader.Mix(h, (int)all[i].Status);
            var people = w.Characters.All;
            for (int i = 0; i < people.Count; i++)
            {
                var c = people[i];
                if (!Present(c)) continue;
                h = LordReader.Mix(h, c.Id.Value);
                h = LordReader.Mix(h, LordReader.PersonReason(w, Def, c));
                h = LordReader.Mix(h, c.JobId);
            }
            for (int i = 0; i < _picked.Count; i++)
            {
                h = LordReader.Mix(h, _picked[i].Value);
                for (int j = i + 1; j < _picked.Count; j++)
                {
                    h = LordReader.Mix(h, w.Relations.Get(_picked[i], _picked[j])?.Label);
                    h = LordReader.Mix(h, w.Relations.Get(_picked[j], _picked[i])?.Label);
                }
            }
            h = LordReader.Mix(h, FullAlert ? 1 : 0);
            h = LordReader.Mix(h, _rejectedKey);
            h = LordReader.Mix(h, _dropped);
            return h;
        }

        static bool Present(Character c) => c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away;

        void Build(World w, GameData data)
        {
            var s = data.Strings;
            _candidates.Clear();
            _pairs.Clear();
            _cost.Clear();
            _expect.Clear();
            if (Def == null)
            {
                Guide = Who = When = SubmitReason = SubmitReasonKey = null;
                CanSubmit = false;
                return;
            }

            // 초상 칸: 요새에 있는 주민, ID 순
            foreach (var c in w.Characters.All)
            {
                if (!Present(c)) continue;
                string why = LordReader.PersonReason(w, Def, c);
                string sub = why != null ? LordReader.Text(data, why) : data.Job(c.JobId ?? JobKinds.None)?.Name ?? "";
                _candidates.Add(new DinnerCandidate(c.Id, c.Name, sub, why, _picked.Contains(c.Id)));
            }

            // 안내 줄: 상한 넘김 > 거절 > 뺀 사람 > 고르기 안내
            GuideBad = FullAlert || _rejectedKey != null;
            Guide = FullAlert ? s.Get("lord.pick.full", Max.ToString())
                : _rejectedKey != null ? s.Get("lord.pick.rejected", LordReader.Text(data, _rejectedKey, Min.ToString(), Max.ToString()))
                : _dropped != null ? s.Get("lord.pick.dropped", _dropped)
                : s.Get("lord.pick.guide", Min.ToString(), Max.ToString(), _picked.Count.ToString());

            // 사실: 누가 · 언제 · 드는 것 · 사이
            Who = _picked.Count == 0 ? s.Get("lord.pick.who.none") : LordReader.Names(data, w, _picked);
            var q = Occasions.Quote(w, Def, _picked.Count > 0 ? _picked.Count : Min);
            Quote = q;
            When = LordReader.WhenText(data, w, q.Day, q.Hour);
            _cost.Add(new DinnerCostPart(s.Get("lord.pick.cost.attention", q.Attention.ToString()), w.Lord.Attention < q.Attention));
            var eco = w.Economy;
            if (q.Buy > 0)
            {
                bool foodShort = eco == null || q.Buy > eco.Market.Stock(ItemIds.Food) || eco.Treasury.Balance < q.Silver;
                _cost.Add(new DinnerCostPart(s.Get("lord.pick.cost.food.buy", q.Food.ToString(), q.FromStock.ToString(), q.Buy.ToString(), q.Silver.ToString()), foodShort));
            }
            else if (q.Food > 0) _cost.Add(new DinnerCostPart(s.Get("lord.pick.cost.food", q.Food.ToString()), false));

            for (int i = 0; i < _picked.Count; i++)
                for (int j = i + 1; j < _picked.Count; j++)
                    _pairs.Add(Pair(w, data, _picked[i], _picked[j]));

            // 예상: 앙숙 쌍마다 다툼, 일터가 자리의 장소인 직무마다 일터를 비움, 없으면 열린 말
            foreach (var p in _pairs)
                if (p.Hostile) _expect.Add(s.Get("lord.pick.expect.quarrel", w.Characters.Get(p.A)?.Name ?? LordReader.Unknown(data), w.Characters.Get(p.B)?.Name ?? LordReader.Unknown(data)));
            var jobs = new List<string>();
            foreach (var id in _picked)
            {
                var job = data.Job(w.Characters.Get(id)?.JobId);
                if (job == null || job.Workplace != Def.Gather.Place || jobs.Contains(job.Id)) continue;
                jobs.Add(job.Id);
                _expect.Add(s.Get("lord.pick.expect.away", job.Name));
            }
            if (_expect.Count == 0) _expect.Add(s.Get("lord.pick.expect.open"));

            // [차린다]: Sim 판정 그대로
            SubmitReasonKey = Occasions.Check(w, ToCommand());
            CanSubmit = SubmitReasonKey == null && Sent == null;
            SubmitReason = SubmitReasonKey == null ? null : LordReader.Text(data, SubmitReasonKey, Min.ToString(), Max.ToString());
        }

        DinnerPairLine Pair(World w, GameData data, CharacterId a, CharacterId b)
        {
            var s = data.Strings;
            string an = w.Characters.Get(a)?.Name ?? LordReader.Unknown(data), bn = w.Characters.Get(b)?.Name ?? LordReader.Unknown(data);
            string ab = w.Relations.Get(a, b)?.Label, ba = w.Relations.Get(b, a)?.Label;
            string text = ab == null && ba == null ? s.Get("lord.pick.pair.strangers", an, bn)
                : ab == ba ? s.Get("lord.pick.pair.same", an, bn, LordReader.LabelName(data, ab))
                : s.Get("lord.pick.pair.diff", an, bn, LordReader.LabelName(data, ab), LordReader.LabelName(data, ba));
            string backstory = null;
            foreach (var line in _backstories)
                if (line.Is(a, b) && line.Text != null) { backstory = line.Text; break; }
            return new DinnerPairLine(a, b, text, backstory, Occasions.HostilePair(w, a, b));
        }

        /// <summary>드는 것 한 줄. 모자란 토막을 open·close로 감싼다(패널이 색 태그를 준다).</summary>
        public string CostLine(GameData data, string shortOpen = "", string shortClose = "")
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _cost.Count; i++)
            {
                if (i > 0) sb.Append(data.Strings.Get("lord.pick.cost.sep"));
                if (_cost[i].Short) sb.Append(shortOpen).Append(_cost[i].Text).Append(shortClose);
                else sb.Append(_cost[i].Text);
            }
            return sb.ToString();
        }

        /// <summary>보낼 명령: 고른 사람을 CharacterId 순으로.</summary>
        public HoldOccasionCommand ToCommand() => new HoldOccasionCommand(Def?.Id, new List<CharacterId>(_picked));

        /// <summary>
        /// [차린다] (07 7.17): HoldOccasion을 넣기만 한다. 판정이 막혔거나 이미 보낸 명령이 있으면 아무것도 하지 않고 null.
        /// </summary>
        public HoldOccasionCommand Submit(World w)
        {
            if (Def == null || Sent != null || Occasions.Check(w, ToCommand()) != null) return null;
            var cmd = ToCommand();
            w.Enqueue(cmd);
            Sent = cmd;
            _sentWorld = w;
            CanSubmit = false;
            return cmd;
        }

        /// <summary>
        /// 보낸 명령의 결과를 읽는다 (Commands.History). 처리됐으면 Sent를 비우고 결과를 돌려준다.
        /// 거절이면 rejectedKey에 키를 준다. 세계가 바뀌었으면(불러오기) 기다리지 않는다.
        /// </summary>
        public DinnerSent Poll(World w, out string rejectedKey)
        {
            rejectedKey = null;
            if (Sent == null) return DinnerSent.None;
            if (w != _sentWorld)
            {
                Sent = null;
                _sentWorld = null;
                return DinnerSent.None;
            }
            var history = w.Commands.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                var r = history[i];
                if (r.AppliedTick < Sent.EnqueuedTick) break; // 넣기 전에 처리된 기록은 더 볼 까닭이 없다
                if (r.Command != Sent) continue;
                Sent = null;
                _sentWorld = null;
                if (r.Result.Accepted) return DinnerSent.Accepted;
                rejectedKey = r.Result.ErrorKey;
                return DinnerSent.Rejected;
            }
            return DinnerSent.Waiting;
        }
    }
}
