using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Lord;

namespace Talehold.Sim.Run
{
    /// <summary>
    /// 성주의 손잡이 지표 (24.15, 08 8.9 "성주의 손잡이 지표", 단계 1c). 세계를 읽기만 한다(상태 해시에 닿지 않는다).
    /// 러너가 사실마다 OnFact를, 틱마다 AfterTick을, 끝에 Finish를 부른다. 자리 기록의 상태가 바뀌는 것을 틱 뒤에 보고 센다.
    /// "차려지기 직전" 값은 모이는 동안 마지막으로 잰 틱의 값이다(차려진 틱의 첫 대화가 값을 바꾸기 전).
    /// </summary>
    public sealed class LeverMetrics
    {
        public const string FoldWave = "wave_alert", FoldPlaceChanged = "place_changed", FoldPlaceUnusable = "place_unusable",
            FoldBelowMin = "below_min", FoldTimeout = "timeout";
        public const string OnWay = "on_way", NotStarted = "not_started";
        const string FailSuffix = ".fail";

        readonly GameData _data;
        readonly RunMetrics _m;
        readonly long _startTick;
        readonly HashSet<string> _occasionStorylets = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>자리 장소 시설의 처음 레벨 (CanteenGrowDay). 처음 본 틱에 잰다.</summary>
        readonly Dictionary<string, int> _startLevels = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>자리마다: 지난번 본 상태, 본 빠진 사람 수, 차려지기 직전 쌍 값, 손님별 마지막 상태.</summary>
        sealed class Watch
        {
            public OccasionStatus Status;
            public int DroppedSeen, LeftSeen;
            public readonly List<PairSnap> Pairs = new List<PairSnap>();
            public readonly Dictionary<int, string> LastState = new Dictionary<int, string>();
        }

        struct PairSnap
        {
            public CharacterId A, B;
            public float AB, BA;
            public bool Hostile;
        }

        /// <summary>DinnersToFriend의 쌍(작은 ID, 큰 ID): 처음 식탁에서 낯선 쌍이었나, 함께 차려진 식탁 수, 친구 문턱에 닿았나.</summary>
        sealed class PairCount { public bool Eligible; public int Shared; public bool Reached; }

        readonly Dictionary<int, Watch> _watch = new Dictionary<int, Watch>();
        readonly Dictionary<long, PairCount> _pairs = new Dictionary<long, PairCount>();
        readonly List<long> _pairOrder = new List<long>();
        /// <summary>접힘 사실의 계기: 명령 사실 ID → 계기 사실 종류(없으면 키 없음).</summary>
        readonly Dictionary<long, LogType> _cancelTrigger = new Dictionary<long, LogType>();
        /// <summary>식탁의 대화 사실 ID (악화 사실이 이것을 계기로 가리킨다) → 쌍이 사이가 나빴나.</summary>
        readonly Dictionary<long, bool> _talkFacts = new Dictionary<long, bool>();

        public LeverMetrics(GameData data, World world, RunMetrics metrics)
        {
            _data = data;
            _m = metrics;
            _startTick = world.Clock.Tick;
            foreach (var s in data.Storylets)
                if (s.Trigger?.Type == StoryletTriggers.OnOccasion) _occasionStorylets.Add(s.Id);
            foreach (var def in world.Occasions.Defs)
            {
                string place = def.Gather?.Place;
                if (place == null || _m.PlaceGrowDay.ContainsKey(place)) continue;
                _m.PlaceGrowDay[place] = -1;
            }
        }

        // ---------- 사실 (틱 11단계, 사실 차례대로) ----------

        public void OnFact(World w, LogEntry e)
        {
            if (e.Type == LogType.Storylet && _occasionStorylets.Contains(e.SubType)) Inc(_m.OccasionEvents, e.SubType);
            if (e.SubType == Occasions.ConcernKind) CountConcern(w, e);
            if (e.SubType == Occasions.CancelledKind)
            {
                // 원인 = 명령 사실(Command) + 있으면 계기(Trigger) (Occasions.Cancel). 원인 차례는 비중·ID로 정렬되므로 종류로 찾는다.
                EntryId command = default, trigger = default;
                foreach (var c in e.Causes)
                {
                    if (c.Kind == CauseKind.Command) command = c.Entry;
                    else if (c.Kind == CauseKind.Trigger) trigger = c.Entry;
                }
                var t = trigger.IsValid ? w.Log.Get(trigger) : null;
                if (command.IsValid && t != null) _cancelTrigger[command.Value] = t.Type;
            }
            if (e.Type != LogType.Interaction || _data.Interaction(e.SubType) == null) return;
            bool? hostile = null;
            foreach (var c in e.Causes)
            {
                if (_talkFacts.TryGetValue(c.Entry.Value, out bool h)) { hostile = h; break; } // 식탁의 대화가 번진 악화
                var cause = w.Log.Get(c.Entry);
                if (cause == null || cause.SubType != Occasions.HeldKind) continue;
                hostile = HostileAtTable(w, c.Entry, e);
                break;
            }
            if (hostile == null) return;
            _talkFacts[e.Id.Value] = hostile.Value;
            string key = e.SubType + (e.TextKey != null && e.TextKey.EndsWith(FailSuffix, StringComparison.Ordinal) ? FailSuffix : "");
            Inc(_m.TableTalk, key);
            if (hostile.Value) Inc(_m.TableTalkHostile, key);
        }

        /// <summary>대화 사실의 두 사람이 차려지기 직전 사이가 나쁜 쌍이었나.</summary>
        bool HostileAtTable(World w, EntryId held, LogEntry talk)
        {
            if (talk.Actors.Count < 2) return false;
            foreach (var r in w.Occasions.All)
            {
                if (r.HeldFact != held || !_watch.TryGetValue(r.Id.Value, out var watch)) continue;
                foreach (var p in watch.Pairs)
                    if ((p.A == talk.Actors[0] && p.B == talk.Actors[1]) || (p.A == talk.Actors[1] && p.B == talk.Actors[0])) return p.Hostile;
            }
            return Occasions.HostilePair(w, talk.Actors[0], talk.Actors[1]);
        }

        // ---------- 틱 뒤 ----------

        /// <summary>근심의 출처 (24.6): 기분 요인 근심이면 요인 ID(문구 인자 셋째), 아니면 Condition 원인 사실의 종류.</summary>
        void CountConcern(World w, LogEntry e)
        {
            _m.ConcernsHeard++;
            string factor = e.TextArgs != null && e.TextArgs.Count > 2 ? e.TextArgs[2] : null;
            if (!string.IsNullOrEmpty(factor)) { Inc(_m.ConcernSources, factor); return; }
            foreach (var c in e.Causes)
                if (c.Kind == CauseKind.Condition) { Inc(_m.ConcernSources, w.Log.Get(c.Entry)?.SubType ?? "-"); return; }
            Inc(_m.ConcernSources, "-");
        }

        /// <summary>
        /// 인용 잠김 표본 (24.15 MeritOpenResidents·잠긴 갈래 비율): 생활 단계 날마다 lord.attentionHour:00에 Active 주민마다,
        /// 인용이 필요한 갈래마다 인용 후보가 있는지 본다. 상 갈래(silver &gt; 0)가 하나라도 열린 주민 수를 더한다.
        /// </summary>
        void SampleCites(World w)
        {
            if (w.Run.Phase != RunPhase.Life || w.Clock.MinuteOfDay != _data.Balance.Lord.AttentionHour * SimClock.MinutesPerHour) return;
            bool any = false;
            int open = 0;
            foreach (var c in w.Characters.All)
            {
                if (c.Status != CharacterStatus.Active) continue;
                bool merit = false;
                foreach (var def in w.Occasions.Defs)
                    foreach (var o in def.Options)
                    {
                        if (!o.NeedsCite) continue;
                        any = true;
                        string key = def.Id + "." + o.Id;
                        Inc(_m.CiteChecks, key);
                        if (Occasions.CiteCandidates(w, def, o, c.Id).Count == 0) Inc(_m.CiteLocked, key);
                        else if (o.Silver > 0) merit = true;
                    }
                if (merit) open++;
            }
            if (!any) return;
            _m.MeritOpenSum += open;
            _m.MeritSamples++;
        }

        public void AfterTick(World w)
        {
            GrowDays(w);
            SampleCites(w);
            var all = w.Occasions.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (!_watch.TryGetValue(r.Id.Value, out var watch))
                {
                    watch = new Watch { Status = OccasionStatus.Booked };
                    _watch[r.Id.Value] = watch;
                    _m.AttentionSpent += r.AttentionPaid;
                }
                var def = w.Occasions.Def(r.Kind);
                if (def == null) continue;
                // 새로 빠진 사람의 까닭: 지금 질의한 까닭, 없으면 모이는 동안 마지막으로 본 상태.
                for (int k = watch.DroppedSeen; k < r.Dropped.Count; k++)
                {
                    var id = r.Dropped[k];
                    string why = Occasions.UnavailableReason(w, def, w.Characters.Get(id), r.Active ? r : null);
                    if (why == null) watch.LastState.TryGetValue(id.Value, out why);
                    Inc(_m.AbsentReasons, "drop:" + (why ?? NotStarted));
                    _m.GuestsDropped++;
                }
                watch.DroppedSeen = r.Dropped.Count;
                // 차려진 뒤 자리를 뜬 손님: 그 틱에 하고 있는 행동(자리 행동을 끊은 것). 끝난 행동이면 "-".
                for (int k = watch.LeftSeen; k < r.Left.Count; k++)
                {
                    var c = w.Characters.Get(r.Left[k]);
                    Inc(_m.LeftActions, c?.Action == null || c.Action.Completed ? "-" : c.Action.Def.Id);
                }
                watch.LeftSeen = r.Left.Count;

                if (r.Status == watch.Status)
                {
                    // 잡힌 동안에도 잰다: 손님이 이미 자리에 있으면 모이기 시작한 틱에 바로 차려질 수 있다.
                    if (r.Open) Sample(w, def, r, watch);
                    continue;
                }
                var before = watch.Status;
                watch.Status = r.Status;
                switch (r.Status)
                {
                    case OccasionStatus.Gathering: Sample(w, def, r, watch); break;
                    case OccasionStatus.Held: OnHeld(w, r, watch); break;
                    case OccasionStatus.Done: OnDone(w, r, watch); break;
                    case OccasionStatus.Cancelled: OnCancelled(w, def, r, watch, before); break;
                }
            }
        }

        /// <summary>잡힌 동안·모이는 동안: 손님 쌍의 값(차려지기 직전 값으로 쓴다). 모이는 동안은 손님별 상태도.</summary>
        void Sample(World w, OccasionDef def, OccasionRecord r, Watch watch)
        {
            watch.Pairs.Clear();
            var ps = r.Participants;
            for (int i = 0; i < ps.Count; i++)
                for (int j = i + 1; j < ps.Count; j++)
                {
                    var a = ps[i].Value < ps[j].Value ? ps[i] : ps[j];
                    var b = a == ps[i] ? ps[j] : ps[i];
                    watch.Pairs.Add(new PairSnap { A = a, B = b, AB = Affinity(w, a, b), BA = Affinity(w, b, a), Hostile = Occasions.HostilePair(w, a, b) });
                }
            if (r.Status != OccasionStatus.Gathering) return;
            foreach (var id in ps)
            {
                var c = w.Characters.Get(id);
                string state = Occasions.UnavailableReason(w, def, c, r);
                if (state == null) state = Arrived(w, def, r, c) ? null : OccasionProgress.InScene(w, def, r, c) ? OnWay : NotStarted;
                if (state == null) watch.LastState.Remove(id.Value); else watch.LastState[id.Value] = state;
            }
        }

        static bool Arrived(World w, OccasionDef def, OccasionRecord r, Character c) => OccasionProgress.Arrived(w, def, r, c);

        void OnHeld(World w, OccasionRecord r, Watch watch)
        {
            Inc(_m.OccasionsHeld, r.Kind);
            if (r.Option != null) Inc(_m.OptionsHeld, r.Kind + "." + r.Option);
            CheckReward(w, r);
            var labels = _data.Balance.Seats.FriendLabels;
            foreach (var p in watch.Pairs)
            {
                if (!Has(r.Participants, p.A) || !Has(r.Participants, p.B)) continue;
                long key = Key(p.A, p.B);
                if (!_pairs.TryGetValue(key, out var pc))
                {
                    float stranger = _data.Balance.Headless.LeverAll.StrangerAffinity; // 낯선 쌍의 기준 (24.15 DinnersToFriend, 08 8.9)
                    pc = new PairCount { Eligible = Math.Abs(p.AB) < stranger && Math.Abs(p.BA) < stranger };
                    _pairs[key] = pc;
                    _pairOrder.Add(key);
                }
                if (!pc.Eligible || pc.Reached) continue;
                if (Friends(w, labels, p.A, p.B)) { Reach(pc); continue; } // 식탁 사이에 친구가 됐다
                pc.Shared++;
            }
        }

        /// <summary>
        /// 상의 은화 흐름 (24.15 보존 위반 0): 상 갈래로 차려진 자리의 금고 장부에서 차려짐 사실의 몫이 −(한 사람 몫 × 참석자 수)와 같아야 한다.
        /// 상이 없는 자리에 그 사실 몫이 있어도 위반이다.
        /// </summary>
        void CheckReward(World w, OccasionRecord r)
        {
            int silver = w.Occasions.Def(r.Kind)?.Option(r.Option)?.Silver ?? 0;
            int expected = -r.RewardPaid * r.Participants.Count;
            _m.RewardSilver -= expected;
            float booked = 0f;
            var items = w.Economy?.Treasury.Ledger.Items;
            if (items != null)
                for (int i = 0; i < items.Count; i++) if (items[i].Entry == r.HeldFact) booked += items[i].Delta;
            if (Math.Abs(booked - expected) > 0.5f || (silver <= 0 && r.RewardPaid != 0)) _m.SilverFlowViolations++;
        }

        void OnDone(World w, OccasionRecord r, Watch watch)
        {
            _m.TablesDone++;
            _m.GuestsLeft += r.Left.Count;
            var labels = _data.Balance.Seats.FriendLabels;
            float before = 0, after = 0;
            bool hostile = false;
            foreach (var p in watch.Pairs)
            {
                if (!Has(r.Participants, p.A) || !Has(r.Participants, p.B)) continue;
                if (_pairs.TryGetValue(Key(p.A, p.B), out var pc) && pc.Eligible && !pc.Reached && Friends(w, labels, p.A, p.B)) Reach(pc);
                if (!p.Hostile) continue;
                hostile = true;
                before += p.AB + p.BA;
                after += Affinity(w, p.A, p.B) + Affinity(w, p.B, p.A);
            }
            if (!hostile) return;
            if (after > before) _m.HostileUp++;
            else if (after < before) _m.HostileDown++;
            else _m.HostileSame++;
        }

        void OnCancelled(World w, OccasionDef def, OccasionRecord r, Watch watch, OccasionStatus before)
        {
            Inc(_m.OccasionsCancelled, r.Kind);
            _m.AttentionRefunded += r.AttentionPaid;
            string reason;
            if (_cancelTrigger.TryGetValue(r.CommandFact.Value, out var type)) reason = type == LogType.Phase ? FoldWave : FoldPlaceChanged;
            else if (r.Participants.Count < def.MinParticipants) reason = FoldBelowMin;
            else if (before == OccasionStatus.Booked) reason = FoldPlaceUnusable;
            else reason = FoldTimeout;
            Inc(_m.FoldReasons, reason);
            if (reason != FoldTimeout) return;
            foreach (var id in r.Participants)
                if (watch.LastState.TryGetValue(id.Value, out var state)) Inc(_m.AbsentReasons, "late:" + state);
        }

        void GrowDays(World w)
        {
            var facilities = w.Map?.Facilities;
            if (facilities == null) return;
            foreach (var def in w.Occasions.Defs)
            {
                string place = def.Gather?.Place;
                if (place == null || !_m.PlaceGrowDay.TryGetValue(place, out int day) || day >= 0) continue;
                var entry = facilities.Find(place);
                if (entry == null) continue;
                if (!_startLevels.TryGetValue(place, out int start)) { _startLevels[place] = entry.Level; continue; }
                if (entry.Level > start) _m.PlaceGrowDay[place] = w.Clock.Day;
            }
        }

        public void Finish(World w)
        {
            var labels = _data.Balance.Seats.FriendLabels;
            foreach (long key in _pairOrder)
            {
                var pc = _pairs[key];
                if (!pc.Eligible || pc.Reached) continue;
                var a = new CharacterId((int)(key >> 32));
                var b = new CharacterId((int)(key & 0xffffffff));
                if (pc.Shared > 0 && Friends(w, labels, a, b)) Reach(pc);
                else _m.DinnersToFriendUnreached++;
            }
            var history = w.Commands.History;
            for (int i = 0; i < history.Count; i++)
            {
                if (!(history[i].Command is HoldOccasionCommand)) continue;
                _m.OccasionsSent++;
                if (history[i].Result.Accepted) _m.OccasionsAccepted++;
                else Inc(_m.OccasionRejects, history[i].Result.ErrorKey ?? "-");
            }
            _m.DaysRun = (w.Clock.Tick - _startTick) / (double)SimClock.MinutesPerDay;
        }

        void Reach(PairCount pc)
        {
            pc.Reached = true;
            _m.DinnersToFriend.Add(pc.Shared);
        }

        static bool Friends(World w, IReadOnlyList<string> labels, CharacterId a, CharacterId b) =>
            IsFriend(w.Relations.Get(a, b)?.Label, labels) || IsFriend(w.Relations.Get(b, a)?.Label, labels);

        static bool IsFriend(string label, IReadOnlyList<string> labels)
        {
            if (label == null || labels == null) return false;
            for (int i = 0; i < labels.Count; i++) if (labels[i] == label) return true;
            return false;
        }

        static float Affinity(World w, CharacterId a, CharacterId b) => w.Relations.Get(a, b)?.Affinity.Value ?? 0f;

        static bool Has(IReadOnlyList<CharacterId> list, CharacterId id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
            return false;
        }

        static long Key(CharacterId a, CharacterId b) => ((long)a.Value << 32) | (uint)b.Value;

        static void Inc(SortedDictionary<string, int> d, string key) => d[key] = (d.TryGetValue(key, out var v) ? v : 0) + 1;
    }
}
