using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;
using Talehold.Sim.Run;

namespace Talehold.View.Lord
{
    /// <summary>부름 판의 갈래 한 줄 (07 7.17 부름 판): 이름, 열렸으면 드는 것, 잠겼으면 까닭.</summary>
    public sealed class AudienceOptionRow
    {
        public string Id { get; }
        public string Label { get; }
        /// <summary>잠긴 까닭의 키 (Occasions.OptionStates의 거절 키, 사람 까닭이 있으면 그 키). 열렸으면 null.</summary>
        public string ReasonKey { get; }
        /// <summary>아래 줄: 열렸으면 드는 것, 잠겼으면 까닭.</summary>
        public string Sub { get; }
        public bool Selected { get; }
        public bool NeedsCite { get; }

        public AudienceOptionRow(string id, string label, string reasonKey, string sub, bool selected, bool needsCite)
        {
            Id = id;
            Label = label;
            ReasonKey = reasonKey;
            Sub = sub;
            Selected = selected;
            NeedsCite = needsCite;
        }

        public bool Open => ReasonKey == null;
    }

    /// <summary>인용 후보 한 줄: 그 사실의 문장과 때.</summary>
    public sealed class AudienceCiteRow
    {
        public EntryId Id { get; }
        public string Text { get; }
        public string When { get; }
        public bool Selected { get; }

        public AudienceCiteRow(EntryId id, string text, string when, bool selected)
        {
            Id = id;
            Text = text;
            When = when;
            Selected = selected;
        }
    }

    /// <summary>주민 카드의 [부르기] 단추 (07 7.17): 보이는가, 눌리는가, 아래 한 줄(까닭 또는 안내).</summary>
    public readonly struct SummonButton
    {
        public readonly bool Visible;
        public readonly bool Enabled;
        /// <summary>막힌 까닭의 키. 눌리면 null.</summary>
        public readonly string ReasonKey;
        /// <summary>단추 아래 한 줄: 막혔으면 까닭, 눌리면 안내.</summary>
        public readonly string Line;

        public SummonButton(bool visible, bool enabled, string reasonKey, string line)
        {
            Visible = visible;
            Enabled = enabled;
            ReasonKey = reasonKey;
            Line = line;
        }
    }

    /// <summary>
    /// 부름 판 (07 7.17 부름 판, 24.6). 순수 C#이고 Sim을 읽기만 한다. 상태는 HoldOccasion 명령으로만 바꾼다(Submit).
    /// 갈래 줄·인용 후보·사실·예상·[부른다] 판정을 만든다. 판정과 셈은 Sim 질의를 그대로 쓴다
    /// (Occasions.OptionStates·CiteCandidates·Check·Quote·ReturnMinutes·WouldRepeat, LordReader.PersonReason).
    /// </summary>
    public sealed class AudiencePanelModel
    {
        /// <summary>판이 Sim 키 앞에 붙여 먼저 찾는 화면 문구 접두 (07 7.17). 갈래별 문구는 그 뒤에 ".{갈래}"를 더 붙인다.</summary>
        public const string ViewPrefix = "lord.aud.";

        readonly List<AudienceOptionRow> _options = new List<AudienceOptionRow>();
        readonly List<AudienceCiteRow> _cites = new List<AudienceCiteRow>();
        readonly List<string> _expect = new List<string>();
        string _option;
        EntryId _cite;
        string _rejectedKey;
        bool _built;
        World _sentWorld;

        public OccasionDef Def { get; private set; }
        public CharacterId Who { get; private set; }
        public string Title { get; private set; }
        public string Guide { get; private set; }
        public bool GuideBad { get; private set; }
        public IReadOnlyList<AudienceOptionRow> Options => _options;
        /// <summary>고른 갈래 ID. 열린 갈래가 없으면 null.</summary>
        public string Option => _option;
        /// <summary>고른 갈래가 인용을 요구하는가 (인용 후보 칸을 보인다).</summary>
        public bool NeedsCite { get; private set; }
        /// <summary>인용 후보 (최근 먼저, hud.lord.citeRows줄까지).</summary>
        public IReadOnlyList<AudienceCiteRow> Cites => _cites;
        /// <summary>줄 수를 넘어 줄인 후보 수.</summary>
        public int MoreCites { get; private set; }
        /// <summary>고른 인용 사실. 인용이 없으면 무효 ID.</summary>
        public EntryId Cite => _cite;
        public string WhoText { get; private set; }
        public string Basis { get; private set; }
        public string Cost { get; private set; }
        public bool CostShort { get; private set; }
        public string When { get; private set; }
        /// <summary>Sim 셈 (Occasions.Quote, 고른 갈래). 시험이 판정과 맞춰 본다.</summary>
        public OccasionQuote Quote { get; private set; }
        public IReadOnlyList<string> Expectations => _expect;
        public bool CanSubmit { get; private set; }
        public string SubmitReasonKey { get; private set; }
        public string SubmitReason { get; private set; }
        /// <summary>보냈지만 결과를 아직 읽지 않은 명령. 없으면 null.</summary>
        public HoldOccasionCommand Sent { get; private set; }
        public int Signature { get; private set; }

        /// <summary>판이 여는 자리 종류 (balance.json hud.lord.summon). 손잡이가 붙지 않았거나 비었으면 null.</summary>
        public static OccasionDef SummonDef(World w, GameData data)
        {
            string kind = data?.Balance?.Hud?.Lord?.Summon;
            return w?.Occasions == null || string.IsNullOrEmpty(kind) ? null : w.Occasions.Def(kind);
        }

        /// <summary>
        /// 판을 연다: who를 부른다. option·cite가 주어지면(거절 뒤 다시 열 때) 그것을 고른 채로, 아니면 정의 차례로 첫 열린 갈래와 가장 최근 인용 후보.
        /// rejectedKey는 보낸 명령이 거절됐을 때 그 키(안내 줄에 붉게).
        /// </summary>
        public void Open(World w, GameData data, CharacterId who, string option = null, EntryId cite = default, string rejectedKey = null)
        {
            Def = SummonDef(w, data);
            Who = who;
            _option = option;
            _cite = cite;
            _rejectedKey = rejectedKey;
            _built = false;
            Refresh(w, data);
        }

        /// <summary>갈래를 고른다. 잠긴 갈래는 무시한다. 인용은 그 갈래의 가장 최근 후보로 돌아간다. 바뀌었으면 true.</summary>
        public bool Select(World w, GameData data, string option)
        {
            if (Def == null || option == _option) return false;
            foreach (var row in _options)
            {
                if (row.Id != option) continue;
                if (!row.Open) return false;
                _option = option;
                _cite = default;
                _rejectedKey = null;
                _built = false;
                Refresh(w, data);
                return true;
            }
            return false;
        }

        /// <summary>인용 후보를 고른다. 지금 후보에 없는 사실은 무시한다. 바뀌었으면 true.</summary>
        public bool PickCite(World w, GameData data, EntryId cite)
        {
            if (Def == null || cite == _cite) return false;
            foreach (var row in _cites)
            {
                if (row.Id != cite) continue;
                _cite = cite;
                _rejectedKey = null;
                _built = false;
                Refresh(w, data);
                return true;
            }
            return false;
        }

        /// <summary>세계가 바뀌었는지 보고(정수 서명, 할당 없음) 바뀌었으면 다시 만든다. 다시 만들었으면 true.</summary>
        public bool Refresh(World w, GameData data)
        {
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
            if (Def == null || w == null) return h;
            h = LordReader.Mix(h, (int)w.Run.Phase);
            h = LordReader.Mix(h, w.Clock.Day);
            h = LordReader.Mix(h, w.Clock.Hour);
            h = LordReader.Mix(h, w.Lord.Attention);
            if (w.Economy != null) h = LordReader.Mix(h, w.Economy.Treasury.Balance);
            var all = w.Occasions.All;
            h = LordReader.Mix(h, all.Count);
            for (int i = 0; i < all.Count; i++) h = LordReader.Mix(h, (int)all[i].Status);
            h = LordReader.Mix(h, w.Log.Permanent.Count);
            h = LordReader.Mix(h, w.Log.Volatile.Count);
            var c = w.Characters.Get(Who);
            h = LordReader.Mix(h, c == null ? -1 : (int)c.Status);
            h = LordReader.Mix(h, c == null ? -1 : (int)c.Activity);
            h = LordReader.Mix(h, c == null ? null : c.Action?.Def?.Id);
            h = LordReader.Mix(h, _option);
            h = LordReader.Mix(h, (int)_cite.Value);
            h = LordReader.Mix(h, _rejectedKey);
            return h;
        }

        void Build(World w, GameData data)
        {
            var s = data.Strings;
            _options.Clear();
            _cites.Clear();
            _expect.Clear();
            MoreCites = 0;
            NeedsCite = false;
            var c = w?.Characters.Get(Who);
            if (Def == null || c == null)
            {
                Title = Guide = WhoText = Basis = Cost = When = SubmitReason = SubmitReasonKey = null;
                CanSubmit = false;
                return;
            }
            string name = c.Name;
            Title = s.Get("lord.aud.title", name);

            // 갈래 줄: Sim 판정 그대로(OptionStates, 인용은 가장 최근 후보). 사람 까닭이 있으면 그것을 보인다
            string person = LordReader.PersonReason(w, Def, c);
            var states = Occasions.OptionStates(w, Def.Id, Who);
            string firstOpen = null;
            bool chosenOpen = false;
            foreach (var (id, error) in states)
            {
                if (error == null && firstOpen == null) firstOpen = id;
                if (error == null && id == _option) chosenOpen = true;
            }
            if (!chosenOpen) { _option = firstOpen; _cite = default; }
            foreach (var (id, error) in states)
            {
                var o = Def.Option(id);
                string key = error == null ? null : person ?? error;
                string sub = key != null ? ReasonText(data, Def, o, key) : OptionHint(w, data, o);
                _options.Add(new AudienceOptionRow(id, OptionLabel(data, Def, id), key, sub, id == _option, o.NeedsCite));
            }

            var option = Def.Option(_option);
            NeedsCite = option != null && option.NeedsCite;

            // 인용 후보: 최근 먼저(Sim 차례 그대로). 고른 것이 없거나 후보에서 사라졌으면 가장 최근으로.
            // 줄은 hud.lord.citeRows까지. 고른 후보가 줄 밖이면 마지막 줄을 그것으로 바꾼다.
            if (NeedsCite)
            {
                var candidates = Occasions.CiteCandidates(w, Def, option, Who);
                int selectedAt = -1;
                for (int i = 0; i < candidates.Count; i++) if (candidates[i].Id == _cite) selectedAt = i;
                if (selectedAt < 0) { _cite = candidates.Count > 0 ? candidates[0].Id : default; selectedAt = candidates.Count > 0 ? 0 : -1; }
                int rows = System.Math.Min(candidates.Count, System.Math.Max(1, data.Balance.Hud.Lord.CiteRows));
                for (int i = 0; i < rows; i++)
                {
                    var e = candidates[i == rows - 1 && selectedAt >= rows ? selectedAt : i];
                    _cites.Add(new AudienceCiteRow(e.Id, FactText(data, e), Info.ResidentInfo.TimeText(s, e.Tick), e.Id == _cite));
                }
                MoreCites = candidates.Count - _cites.Count;
            }
            else _cite = default;

            // 안내 줄: 거절 > 사람 까닭 > 고르기 안내
            GuideBad = _rejectedKey != null || person != null;
            Guide = _rejectedKey != null ? s.Get("lord.aud.rejected", ReasonText(data, Def, option, person ?? _rejectedKey))
                : person != null ? s.Get("lord.aud.gone", name, ReasonText(data, Def, option, person))
                : s.Get(NeedsCite ? "lord.aud.guide.cite" : "lord.aud.guide");

            // 사실: 누구를 · 근거 · 드는 것 · 언제
            var job = data.Job(c.JobId ?? JobKinds.None)?.Name;
            WhoText = string.IsNullOrEmpty(job) ? name : s.Get("lord.aud.who", name, job);
            var cited = _cite.IsValid ? w.Log.Get(_cite) : null;
            Basis = cited != null ? s.Get("lord.aud.basis", FactText(data, cited), Info.ResidentInfo.TimeText(s, cited.Tick))
                : s.Get(NeedsCite ? "lord.aud.basis.missing" : "lord.aud.basis.none");
            var q = Occasions.Quote(w, Def, 1, _option);
            Quote = q;
            long treasury = w.Economy?.Treasury.Balance ?? 0;
            CostShort = w.Lord.Attention < q.Attention || treasury < q.Silver + q.Reward;
            Cost = q.Reward > 0 ? s.Get("lord.aud.cost.silver", q.Attention.ToString(), q.Reward.ToString(), name)
                : s.Get("lord.aud.cost", q.Attention.ToString());
            int back = Occasions.ReturnMinutes(w, c);
            string timeout = Def.Gather.TimeoutMinutes.ToString();
            When = Def.Gather.When == OccasionWhen.Hour ? LordReader.WhenText(data, w, q.Day, q.Hour)
                : back > 0 ? s.Get("lord.aud.when.back", back.ToString(), timeout)
                : s.Get("lord.aud.when.now", timeout);

            // 예상: 되풀이면 덜 먹힌다, 없으면 열린 말
            if (option != null && Occasions.WouldRepeat(w, Def, option, Who)) _expect.Add(s.Get("lord.aud.expect.repeat", option.RepeatWindowDays.ToString()));
            if (_expect.Count == 0) _expect.Add(s.Get("lord.aud.expect.open", name));

            // [부른다]: Sim 판정 그대로
            string check = _option == null ? FirstError(states) : Occasions.Check(w, ToCommand());
            SubmitReasonKey = check == null ? null : person ?? check; // 사람 까닭이 있으면 그 사람의 말로
            CanSubmit = SubmitReasonKey == null && Sent == null;
            SubmitReason = SubmitReasonKey == null ? null : ReasonText(data, Def, option, SubmitReasonKey);
        }

        static string FirstError(List<(string option, string error)> states)
        {
            foreach (var (_, error) in states) if (error != null) return error;
            return null;
        }

        /// <summary>갈래 이름 (occasion.{종류}.{갈래}).</summary>
        public static string OptionLabel(GameData data, OccasionDef def, string option)
        {
            string key = (def.LabelKey ?? "occasion." + def.Id) + "." + option;
            return data.Strings.Has(key) ? data.Strings.Get(key) : option;
        }

        /// <summary>열린 갈래의 아래 줄: 드는 것 (Occasions.Quote, 한 사람).</summary>
        string OptionHint(World w, GameData data, OccasionOptionDef o)
        {
            var q = Occasions.Quote(w, Def, 1, o.Id);
            return q.Reward > 0 ? data.Strings.Get("lord.aud.option.hint.silver", q.Attention.ToString(), q.Reward.ToString())
                : data.Strings.Get("lord.aud.option.hint", q.Attention.ToString());
        }

        /// <summary>
        /// Sim 키의 판 문구 (07 7.17): lord.aud.{키}.{갈래} → lord.aud.{키} → 띠·고르기판 문구(LordReader.Text). 인자는 인용 기간(일).
        /// 키로 갈래를 나누지 않고 문자열 표만 본다.
        /// </summary>
        public static string ReasonText(GameData data, OccasionDef def, OccasionOptionDef option, string key)
        {
            if (key == null) return null;
            var s = data.Strings;
            string days = (option?.CiteWindowDays ?? 0).ToString();
            string byOption = option == null ? null : ViewPrefix + key + "." + option.Id;
            if (byOption != null && s.Has(byOption)) return s.Get(byOption, days);
            if (s.Has(ViewPrefix + key)) return s.Get(ViewPrefix + key, days);
            return LordReader.Text(data, key, (def?.MinParticipants ?? 0).ToString(), (def?.MaxParticipants ?? 0).ToString());
        }

        /// <summary>사실의 문장(textKey·textArgs 그대로). 문구 키가 없으면 "잊힌 일".</summary>
        static string FactText(GameData data, LogEntry e) =>
            e.TextKey == null ? data.Strings.Get("info.forgotten") : data.Strings.Get(e.TextKey, e.TextArgs);

        /// <summary>보낼 명령: 부를 사람 한 명, 고른 갈래, 고른 인용 사실.</summary>
        public HoldOccasionCommand ToCommand() => new HoldOccasionCommand(Def?.Id, new[] { Who }, option: _option, cite: _cite);

        /// <summary>
        /// [부른다] (07 7.17): HoldOccasion을 넣기만 한다. 판정이 막혔거나 이미 보낸 명령이 있으면 아무것도 하지 않고 null.
        /// </summary>
        public HoldOccasionCommand Submit(World w)
        {
            if (Def == null || Sent != null || _option == null || Occasions.Check(w, ToCommand()) != null) return null;
            var cmd = ToCommand();
            w.Enqueue(cmd);
            Sent = cmd;
            _sentWorld = w;
            CanSubmit = false;
            return cmd;
        }

        /// <summary>보낸 명령의 결과를 읽는다 (Commands.History). 식탁 판과 같은 길(DinnerPickerModel.Poll).</summary>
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
                if (r.AppliedTick < Sent.EnqueuedTick) break;
                if (r.Command != Sent) continue;
                Sent = null;
                _sentWorld = null;
                if (r.Result.Accepted) return DinnerSent.Accepted;
                rejectedKey = r.Result.ErrorKey;
                return DinnerSent.Rejected;
            }
            return DinnerSent.Waiting;
        }

        /// <summary>
        /// 주민 카드의 [부르기] (07 7.17): 부를 종류가 없거나 전투 단계면 숨긴다. 갈래를 정의 차례로 물어(Occasions.OptionCheck)
        /// 하나라도 열리면 눌린다. 모두 잠겼으면 사람 까닭(LordReader.PersonReason), 없으면 인용이 필요 없는 첫 갈래의 거절 키
        /// (모든 갈래가 같이 막히는 까닭), 그것도 없으면 첫 갈래의 키. 첫 열린 갈래에서 멈춰 인용 후보 훑기를 줄인다.
        /// </summary>
        public static SummonButton Button(World w, GameData data, CharacterId who)
        {
            var def = SummonDef(w, data);
            var c = w?.Characters.Get(who);
            if (def?.Options == null || def.Options.Count == 0 || c == null || w.Run.Phase == RunPhase.Battle) return default;
            var s = data.Strings;
            string common = null, first = null;
            foreach (var o in def.Options)
            {
                string error = Occasions.OptionCheck(w, def, o, who);
                if (error == null) return new SummonButton(true, true, null, s.Get("hud.lord.summon.next", def.Attention.ToString()));
                if (first == null) first = error;
                if (common == null && !o.NeedsCite) common = error;
            }
            string key = LordReader.PersonReason(w, def, c) ?? common ?? first;
            return new SummonButton(true, false, key, ReasonText(data, def, null, key));
        }
    }
}
