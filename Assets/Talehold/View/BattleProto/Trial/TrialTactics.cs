using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>전투 전 대화 한 줄. Side 0 아군 · 1 적 · -1 해설.</summary>
    public sealed class TrialDialogue
    {
        public int Side;
        public TrialUnit Speaker;
        public string Name;
        public string Text;
    }

    /// <summary>룰렛 칸 하나(이번 사건에 맞춰 가중치를 계산한 것).</summary>
    public sealed class TrialWheelSlot
    {
        public TrialOutcomeDef Outcome;
        public float Weight;
    }

    /// <summary>진행 중인 돌발 사건: 어느 분대 전선에서, 무슨 사건이, 룰렛이 어떻게 생겼고, 무엇이 나왔나.</summary>
    public sealed class TrialIncident
    {
        public TrialIncidentDef Def;
        public int Squad;
        public string Where;
        public readonly List<TrialWheelSlot> Slots = new List<TrialWheelSlot>();
        public readonly List<(string label, string value)> Reasons = new List<(string, string)>();
        /// <summary>룰렛 결과 칸 번호 (-1 아직 안 돌림).</summary>
        public int Result = -1;
        /// <summary>판정 장치: roulette · slot. 결과 확률은 같고 보여 주는 방식만 다르다.</summary>
        public string Device = "roulette";
        /// <summary>d100 같은 0~1 값 — 화면 바퀴가 칸 안 어디에 멈출지.</summary>
        public float Spot;
        /// <summary>사건이 난 전투 시각.</summary>
        public float StartTime;
        /// <summary>미리 뽑아 둔 판정 굴림(첫 판정, 행운아 다시). 전투가 계속되는 동안 언제 눌러도 결과가 같다.</summary>
        public float[] Rolls;
        public int RollsUsed;
        public TrialUnit Lucky;
        public bool Rerolled;
        public string Summary;
        public TrialOutcomeDef Outcome => Result >= 0 ? Slots[Result].Outcome : null;
        public float Total => Slots.Sum(s => s.Weight);
    }

    /// <summary>
    /// 방법 A 전술 층: 분대(각 전선)마다 전투 전 전략 선택 → 상성 판정 → 선전포고·대화 → 전투 중 돌발 사건과 방어 룰렛.
    /// 화면은 SetStrategy → Commit → Prelude를 보여 주고, PendingIncident가 생기면 Spin → (Reroll) → ApplyIncident를 부른다.
    /// 헤드리스(테스트·자동)는 Step이 알아서 Commit하고 룰렛도 자동으로 돌린다.
    /// </summary>
    public sealed partial class TrialSim
    {
        public bool Committed { get; private set; }
        /// <summary>참이면 Step이 돌발 사건 룰렛을 자동으로 돌린다(기본). 화면은 거짓으로 두고 직접 돌린다.</summary>
        public bool AutoResolveIncidents = true;
        public TrialIncident PendingIncident { get; private set; }
        public readonly List<TrialDialogue> Prelude = new List<TrialDialogue>();
        public readonly List<TrialIncident> IncidentHistory = new List<TrialIncident>();
        float _nextIncidentCheck;
        bool _luckUsed;

        // ───────────────────────── 전략 ─────────────────────────

        public IEnumerable<TrialSquad> AllySquads => Squads.Where(q => q.Side == 0 && Units.Any(u => u.Squad == q.Id && !u.Summoned));
        public TrialSquad OpponentOf(TrialSquad q) => q.Opponent >= 0 && q.Opponent < Squads.Count ? Squads[q.Opponent] : null;
        public IEnumerable<TrialUnit> Members(TrialSquad q) => Units.Where(u => u.Squad == q.Id && !u.Summoned);

        /// <summary>정찰(암살자·그리핀 기수)이나 망루가 있으면 마주한 적의 전략이 보인다.</summary>
        public bool Revealed(TrialSquad ally) =>
            Defenses.Contains("tower") || Members(ally).Any(u => u.Class.Id == "rogue" || u.Class.Id == "flyer");

        /// <summary>상성: +1 우리가 이김, -1 짐, 0 없음.</summary>
        public int Matchup(string ours, string theirs)
        {
            var a = Cfg.Strategy(ours);
            var b = Cfg.Strategy(theirs);
            if (a == null || b == null) return 0;
            if (a.Beats == b.Id) return 1;
            if (b.Beats == a.Id) return -1;
            return 0;
        }

        public void SetStrategy(TrialSquad q, string id)
        {
            if (Committed || q.Side != 0 || Cfg.Strategy(id) == null) return;
            q.Strategy = id;
        }

        /// <summary>Begin 직후: 분대마다 마주 볼 상대를 정하고 적 분대는 구성에 맞춰 전략을 고른다.</summary>
        void PlanTactics()
        {
            foreach (var q in Squads)
            {
                var foes = Squads.Where(o => o.Side != q.Side).ToList();
                if (foes.Count == 0) continue;
                q.Opponent = foes.OrderBy(o => Math.Abs(o.LaneZ - q.LaneZ)).ThenBy(o => o.Id).First().Id;
            }
            if (Cfg.Strategies.Count == 0) { DrawOmen(); return; }
            foreach (var q in Squads.Where(q => q.Side == 1))
            {
                var members = Members(q).ToList();
                var weights = Cfg.Strategies.Select(s => 1f + members.Count(m => s.Prefer.Contains(m.Class.Id))).ToList();
                float roll = (float)_rng.NextDouble() * weights.Sum();
                int k = 0;
                while (k < weights.Count - 1 && roll >= weights[k]) { roll -= weights[k]; k++; }
                q.Strategy = Cfg.Strategies[k].Id;
            }
            DrawOmen();
        }

        /// <summary>전략을 확정한다: 효과 적용, 상성 판정 카드, 선전포고·대화 대본. 고르지 않은 분대는 지구전.</summary>
        public void Commit()
        {
            if (Committed) return;
            Committed = true;
            string fallback = Cfg.Strategy("hold") != null ? "hold" : Cfg.Strategies.FirstOrDefault()?.Id;
            foreach (var q in Squads.Where(q => q.Side == 0 && q.Strategy == null)) q.Strategy = fallback;
            foreach (var q in Squads)
            {
                var s = Cfg.Strategy(q.Strategy);
                if (s == null) continue;
                foreach (var u in Members(q))
                {
                    if (u.Range > 2.5f) u.Range += s.Range;
                    u.Morale += s.Morale;
                    if (s.Stealth) u.Stealth = true;
                }
            }
            foreach (var q in AllySquads.ToList())
            {
                var foe = OpponentOf(q);
                var s = Cfg.Strategy(q.Strategy);
                if (s == null) continue;
                var j = Card($"{q.Id + 1}분대 전략 · {s.Name}", "strategy");
                j.Lines.Add(("효과", s.Description));
                if (foe != null)
                {
                    var t = Cfg.Strategy(foe.Strategy);
                    j.Lines.Add(("마주한 적", $"{Members(foe).Count()}명 · {t?.Name ?? "?"}"));
                    int m = Matchup(q.Strategy, foe.Strategy);
                    j.Result = m > 0 ? $"상성 우위! 공격 +{Pct(Cfg.CounterAtk)}%" : m < 0 ? $"상성 열세 · 공격 {Pct(-Cfg.CounteredAtk) * -1}%" : "상성 없음";
                }
                AddLog($"{q.Id + 1}분대: {s.Name}" + (foe != null ? $" vs {Cfg.Strategy(foe.Strategy)?.Name}" : ""));
            }
            BuildPrelude();
            ApplyOmen();
        }

        TrialStrategyDef StrategyOf(TrialUnit u) => u.Squad >= 0 && u.Squad < Squads.Count ? Cfg.Strategy(Squads[u.Squad].Strategy) : null;

        int MatchupOf(TrialUnit u)
        {
            if (u.Squad < 0 || u.Squad >= Squads.Count) return 0;
            var q = Squads[u.Squad];
            var foe = OpponentOf(q);
            return foe == null ? 0 : Matchup(q.Strategy, foe.Strategy);
        }

        protected override float AtkBonus(TrialUnit u)
        {
            float b = Time < u.BuffUntil ? u.BuffAtk : 0f;
            var s = StrategyOf(u);
            if (s == null) return b;
            b += s.Atk + (u.Range > 2.5f ? s.RangedAtk : 0f);
            int m = MatchupOf(u);
            if (m > 0) b += Cfg.CounterAtk;
            else if (m < 0) b += Cfg.CounteredAtk;
            return b;
        }

        protected override float TakenMultiplier(TrialUnit u) => (StrategyOf(u)?.Taken ?? 1f) * (Time < u.TakenUntil ? Math.Max(0.1f, 1f + u.TakenMod) : 1f);
        protected override float SpeedMultiplier(TrialUnit u) => StrategyOf(u)?.Speed ?? 1f;
        protected override float HealMultiplier(TrialUnit u) => StrategyOf(u)?.Heal ?? 1f;

        // ───────────────────────── 선전포고·대화 ─────────────────────────

        string Line(string trigger, TrialUnit u, string other)
        {
            var set = (u != null ? Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only == u.Class.Id) : null)
                      ?? (u != null ? Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only != null && u.Traits.Contains(l.Only)) : null)
                      ?? Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only == null);
            if (set == null || set.Lines.Count == 0) return null;
            return string.Format(set.Lines[(int)(_flavor.NextUInt() % (uint)set.Lines.Count)], u?.Name ?? "", other ?? "");
        }

        void Talk(TrialUnit u, string trigger, string other)
        {
            if (u == null) return;
            string text = Line(trigger, u, other);
            if (text == null) return;
            Prelude.Add(new TrialDialogue { Side = u.Side, Speaker = u, Name = u.Side == 0 ? $"{u.Name} · {u.ClassName}" : u.Name, Text = text });
        }

        void Narrate(string text) => Prelude.Add(new TrialDialogue { Side = -1, Name = null, Text = text });

        static readonly string[] CommanderOrder = { "paladin", "lancer", "summoner", "tank", "warrior" };

        void BuildPrelude()
        {
            Prelude.Clear();
            var enemies = Units.Where(u => u.Side == 1 && !u.Summoned).ToList();
            var allies = Units.Where(u => u.Side == 0 && !u.Summoned).ToList();
            if (enemies.Count == 0 || allies.Count == 0) return;
            var boss = enemies.OrderBy(u => { int i = Array.IndexOf(CommanderOrder, u.Class.Id); return i < 0 ? 9 : i; }).ThenByDescending(u => u.MaxHp).ThenBy(u => u.Id).First();
            var leader = allies.OrderByDescending(u => u.Level).ThenByDescending(u => u.Has("brave") ? 1 : 0).ThenByDescending(u => u.Class.Ability == "hymn" ? 1 : 0).ThenBy(u => u.Id).First();

            Narrate($"시험 {TrialLevel}단계 · 맞은편 언덕에 적 {enemies.Count}명이 늘어선다. 날씨는 {W().Name}.");
            Talk(boss, "declare", leader.Name);
            Talk(leader, "reply", boss.Name);

            foreach (var q in AllySquads.Take(3).ToList())
            {
                var foe = OpponentOf(q);
                var s = Cfg.Strategy(q.Strategy);
                var rep = Members(q).OrderByDescending(u => u.Level).ThenBy(u => u.Id).FirstOrDefault(u => u != leader) ?? Members(q).FirstOrDefault();
                if (s != null) Talk(rep, "strategy_" + s.Id, null);
                if (foe == null) continue;
                int m = Matchup(q.Strategy, foe.Strategy);
                var foeRep = Members(foe).OrderBy(u => u.Id).FirstOrDefault(u => u != boss) ?? boss;
                var t = Cfg.Strategy(foe.Strategy);
                if (m != 0) Talk(foeRep, m > 0 ? "enemy_countered" : "enemy_counter", rep?.Name);
                if (t != null && s != null)
                    Narrate($"{q.Id + 1}분대 {s.Name} vs {t.Name} — " + (m > 0 ? "우리가 수를 읽었다!" : m < 0 ? "적이 한 수 위다…" : "정면 승부."));
            }

            var pair = allies.SelectMany(a => allies.Where(b => b != a && a.Squad == b.Squad && b.ResidentId != 0 && a.Friends.Contains(b.ResidentId)).Select(b => (a, b))).FirstOrDefault();
            if (pair.a != null)
            {
                Talk(pair.a, "banter", pair.b.Name);
                Talk(pair.b, "banter_reply", pair.a.Name);
            }
            var coward = allies.FirstOrDefault(u => u.Has("coward") && !u.Has("brave"));
            if (coward != null)
            {
                Talk(coward, "pre_coward", null);
                var comfort = allies.FirstOrDefault(u => u != coward && u.Squad == coward.Squad && coward.Friends.Contains(u.ResidentId))
                              ?? allies.FirstOrDefault(u => u != coward && u.Squad == coward.Squad);
                Talk(comfort, "pre_reassure", coward.Name);
            }
            Narrate("양쪽 깃발이 오른다 — 전투 개시!");
            foreach (var d in Prelude.Where(d => d.Speaker != null)) Log.Add($"0:00 {d.Speaker.Name}: {d.Text}");
        }

        // ───────────────────────── 돌발 사건 ─────────────────────────

        void IncidentTimer(float dt)
        {
            if (!Cfg.IncidentsEnabled || Cfg.Incidents.Count == 0 || Cfg.Outcomes.Count == 0 || PendingIncident != null) return;
            if (IncidentHistory.Count >= Cfg.IncidentMax || Time < Cfg.IncidentFirst) return;
            if (_nextIncidentCheck <= 0f) _nextIncidentCheck = Cfg.IncidentFirst;
            if (Time < _nextIncidentCheck) return;
            _nextIncidentCheck = Time + Cfg.IncidentInterval;
            // 첫 판정은 잘 터지게(최소 75%), 그 뒤로는 IncidentChance
            if (!_rng.Chance(IncidentHistory.Count == 0 ? Math.Max(Cfg.IncidentChance, 0.75f) : Cfg.IncidentChance)) return;
            StartIncident(null);
        }

        /// <summary>돌발 사건을 띄운다(forced는 디버그용 사건 ID). 전선은 살아 있는 아군 분대 중 하나.</summary>
        public TrialIncident StartIncident(string forced)
        {
            if (PendingIncident != null || Over) return PendingIncident;
            var fronts = AllySquads.Where(q => Members(q).Any(u => u.Alive)).ToList();
            if (fronts.Count == 0) return null;
            var def = forced != null ? Cfg.Incidents.Find(i => i.Id == forced) : null;
            if (def == null)
            {
                var weights = Cfg.Incidents.Select(i => NoSpawnEvents && i.Bad == "spawn" ? 0f : i.WeatherWeight.TryGetValue(Weather, out var w) ? w : 1f).ToList();
                float roll = (float)_rng.NextDouble() * weights.Sum();
                int k = 0;
                while (k < weights.Count - 1 && roll >= weights[k]) { roll -= weights[k]; k++; }
                def = Cfg.Incidents[k];
            }
            var q = fronts[_rng.NextInt(fronts.Count)];
            var inc = new TrialIncident { Def = def, Squad = q.Id, Where = $"{q.Id + 1}분대 전선" };
            inc.Device = def.Device ?? (_rng.Chance(Cfg.SlotShare) ? "slot" : "roulette");
            inc.StartTime = Time;
            inc.Rolls = new[] { (float)_rng.NextDouble(), (float)_rng.NextDouble() };
            BuildWheel(inc);
            PendingIncident = inc;
            IncidentHistory.Add(inc);
            AddLog($"돌발 사건! {def.Name} ({inc.Where})");
            return inc;
        }

        void BuildWheel(TrialIncident inc)
        {
            var q = Squads[inc.Squad];
            var members = Members(q).Where(u => u.Alive).ToList();
            float shift = 0f;
            void Add(string label, float v) { if (Math.Abs(v) < 1e-4f) return; shift += v; inc.Reasons.Add((label, (v > 0 ? "방어 +" : "실패 +") + Math.Abs(v).ToString("0.#"))); }
            foreach (var kv in inc.Def.Counters)
            {
                var parts = kv.Key.Split(':');
                if (parts.Length != 2) continue;
                string kind = parts[0], id = parts[1];
                switch (kind)
                {
                    case "class":
                        var c = members.FirstOrDefault(u => u.Class.Id == id);
                        if (c != null) Add($"{c.ClassName} {c.Name}", kv.Value);
                        break;
                    case "trait":
                        int n = Math.Min(3, members.Count(u => u.Has(id)));
                        if (n > 0) Add($"{Cfg.TraitName(id)} ×{n}", kv.Value * n);
                        break;
                    case "defense":
                        if (Defenses.Contains(id)) Add($"시설 {Cfg.Defenses.Find(d => d.Id == id)?.Name ?? id}", kv.Value);
                        break;
                    case "weather":
                        if (Weather == id) Add($"날씨 {W().Name}", kv.Value);
                        break;
                    case "strategy":
                        if (q.Strategy == id) Add($"전략 {Cfg.Strategy(id)?.Name ?? id}", kv.Value);
                        break;
                    case "bond":
                        if (members.Any(a => members.Any(b => b != a && b.ResidentId != 0 && a.Friends.Contains(b.ResidentId)))) Add("분대 안의 우정", kv.Value);
                        break;
                }
            }
            var st = Cfg.Strategy(q.Strategy);
            if (st != null && st.WheelSuccess > 0f) Add($"{st.Name}의 침착함", st.WheelSuccess);
            int m = OpponentOf(q) != null ? Matchup(q.Strategy, OpponentOf(q).Strategy) : 0;
            if (m > 0) Add("전략 상성 우위", Cfg.CounterWheel);
            else if (m < 0) Add("전략 상성 열세", -Cfg.CounterWheel);
            var gambler = members.FirstOrDefault(u => u.Has("gambler"));
            inc.Lucky = _luckUsed ? null : Units.FirstOrDefault(u => u.Side == 0 && u.Alive && u.Has("lucky"));

            float share = Cfg.WheelEdgeShare;
            foreach (var o in Cfg.Outcomes)
            {
                float w = o.Weight;
                if (shift > 0f) { if (o.Id == "success") w += shift; else if (o.Id == "great") w += shift * share; }
                else if (shift < 0f) { if (o.Id == "fail") w += -shift; else if (o.Id == "disaster") w += -shift * share; }
                if (gambler != null && (o.Id == "great" || o.Id == "disaster")) w += Cfg.GamblerWheel;
                inc.Slots.Add(new TrialWheelSlot { Outcome = o, Weight = Math.Max(0.2f, w) });
            }
            if (gambler != null) inc.Reasons.Add(($"과적재 도박 {gambler.Name}", $"대성공·대실패 +{Cfg.GamblerWheel:0.#}"));
            if (inc.Lucky != null) inc.Reasons.Add(($"행운아 {inc.Lucky.Name}", "나쁜 결과면 한 번 다시 돌리기"));
        }

        /// <summary>룰렛을 돌린다(결과만 정하고 아직 적용하지 않는다).</summary>
        public int Spin()
        {
            var inc = PendingIncident;
            if (inc == null) return -1;
            float total = inc.Total;
            float roll = (inc.Rolls != null && inc.RollsUsed < inc.Rolls.Length ? inc.Rolls[inc.RollsUsed++] : (float)_rng.NextDouble()) * total;
            int k = 0;
            float acc = 0f;
            while (k < inc.Slots.Count - 1 && roll >= acc + inc.Slots[k].Weight) { acc += inc.Slots[k].Weight; k++; }
            inc.Result = k;
            inc.Spot = inc.Slots[k].Weight <= 0f ? 0.5f : Clamp((roll - acc) / inc.Slots[k].Weight, 0.05f, 0.95f);
            return k;
        }

        public bool CanReroll => PendingIncident != null && PendingIncident.Result >= 0 && !PendingIncident.Rerolled && PendingIncident.Lucky != null && PendingIncident.Lucky.Alive
                                 && PendingIncident.Outcome.BadScale > 0f;

        /// <summary>행운아가 한 번 다시 돌린다(전투마다 한 번).</summary>
        public int Reroll()
        {
            if (!CanReroll) return -1;
            var inc = PendingIncident;
            inc.Rerolled = true;
            _luckUsed = true;
            Say(inc.Lucky, "reroll", null, 1f, true);
            AddLog($"{inc.Lucky.Name}의 행운: 룰렛을 다시 돌린다!");
            return Spin();
        }

        /// <summary>룰렛 결과를 적용하고 전투를 이어 간다.</summary>
        public void ApplyIncident()
        {
            var inc = PendingIncident;
            if (inc == null) return;
            if (inc.Result < 0) Spin();
            var o = inc.Outcome;
            var q = Squads[inc.Squad];
            var foe = OpponentOf(q);
            var allies = Members(q).Where(u => u.Alive).ToList();
            var enemies = (foe != null ? Members(foe).Where(u => u.Alive).ToList() : new List<TrialUnit>());
            if (enemies.Count == 0) enemies = Units.Where(u => u.Side == 1 && u.Alive && !u.Summoned).ToList();

            var j = Card($"돌발 사건 · {inc.Def.Name}", "event");
            j.Lines.Add(("전선", inc.Where));
            foreach (var r in inc.Reasons) j.Lines.Add(r);
            int pct = (int)Math.Round(inc.Slots[inc.Result].Weight / inc.Total * 100f);
            j.Lines.Add((inc.Device == "slot" ? "슬롯" : "룰렛", $"{o.Name} ({pct}%){(inc.Rerolled ? " · 행운아가 다시 돌림" : "")}"));

            string summary;
            if (o.BadScale > 0f)
            {
                Effect(inc.Def.Bad, inc.Def.BadPower * o.BadScale, inc.Def.BadSeconds, false, q, allies, enemies);
                summary = (inc.Def.BadText ?? inc.Def.Name) + (o.BadScale < 1f ? " (절반)" : o.BadScale > 1f ? " (더 크게!)" : "");
            }
            else if (o.GoodScale > 0f)
            {
                Effect(inc.Def.Good, inc.Def.GoodPower * o.GoodScale, inc.Def.GoodSeconds, true, q, allies, enemies);
                summary = inc.Def.GoodText ?? "역습 성공";
            }
            else summary = "피해 없이 막아냈다";
            j.Result = $"{o.Name} — {summary}";
            inc.Summary = summary;
            AddLog($"{inc.Def.Name}: {o.Name} — {summary}");
            var speaker = allies.OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (speaker != null) Say(speaker, o.Id == "great" ? "incident_great" : o.Id == "disaster" ? "incident_disaster" : o.BadScale > 0f ? "incident_bad" : "incident_good", null, 1f, true);
            PendingIncident = null;
            _nextIncidentCheck = Time + Cfg.IncidentInterval;
        }

        void AutoResolve()
        {
            Spin();
            if (CanReroll) Reroll();
            ApplyIncident();
        }

        /// <summary>효과 하나. favorUs가 참이면 우리에게 유리한 쪽(좋은 효과), 거짓이면 불리한 쪽.</summary>
        void Effect(string kind, float power, float seconds, bool favorUs, TrialSquad q, List<TrialUnit> allies, List<TrialUnit> enemies)
        {
            if (power <= 0f) return;
            var hurtSide = favorUs ? enemies : allies;
            var helpSide = favorUs ? allies : enemies;
            switch (kind)
            {
                case "hurt":
                    foreach (var u in hurtSide.ToList()) Damage(null, u, u.MaxHp * power + u.Def * Cfg.DefenseFactor, "돌발 사건");
                    Fx.Add(new TrialFx { Kind = "boom", X = hurtSide.Count > 0 ? hurtSide.Average(u => u.X) : Cfg.ArenaLength * 0.5f, Z = 0f, Radius = 2f, Time = Time });
                    break;
                case "stun":
                    foreach (var u in hurtSide) { u.StunUntil = Math.Max(u.StunUntil, Time + power); Pop(u, "기절", "info"); }
                    break;
                case "weaken":
                    foreach (var u in hurtSide) { u.BuffAtk = -power; u.BuffUntil = Time + (seconds > 0f ? seconds : 10f); Pop(u, $"공격 −{Pct(power)}%", "info"); }
                    break;
                case "rage":
                    foreach (var u in helpSide) { u.BuffAtk = power; u.BuffUntil = Time + (seconds > 0f ? seconds : 10f); Pop(u, $"공격 +{Pct(power)}%", "info"); }
                    break;
                case "mend":
                    foreach (var u in helpSide) DoHeal(u, u.MaxHp * power);
                    Fx.Add(new TrialFx { Kind = "heal", X = helpSide.Count > 0 ? helpSide.Average(u => u.X) : 0f, Z = 0f, Radius = 3f, Time = Time });
                    break;
                case "rally":
                    if (favorUs)
                    {
                        foreach (var u in allies)
                        {
                            u.Morale += power;
                            if (seconds > 0f) { u.BuffAtk = 0.15f; u.BuffUntil = Time + seconds; }
                            if (u.Fleeing) { u.Fleeing = false; Say(u, "rally", null, 1f); }
                            Pop(u, "사기 ↑", "info");
                        }
                    }
                    else
                    {
                        foreach (var u in allies) { u.Morale = Math.Max(0f, u.Morale - power); Pop(u, "사기 ↓", "info"); }
                        foreach (var u in allies.Where(u => u.Has("coward") && !u.Has("brave") && !u.Fleeing).ToList())
                            FleeCheck(u, Math.Min(0.9f, Cfg.CowardFleeChance * 3f), "탈영 조짐");
                    }
                    break;
                case "spawn":
                    if (favorUs) break;
                    int count = Math.Max(1, (int)Math.Round(power));
                    var sq = AddSquad(1);
                    sq.AnchorX = Cfg.ArenaLength + 1f;
                    sq.LaneZ = q.LaneZ;
                    sq.Opponent = q.Id;
                    var fronts = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row == "front").ToList();
                    if (fronts.Count == 0) fronts = Cfg.Enemies;
                    for (int i = 0; i < count; i++)
                    {
                        var e = fronts[_rng.NextInt(fronts.Count)];
                        var u = AddUnit(sq, Cfg.Class(e.Class), e.Name, TrialLevel, null, null);
                        u.X = u.PrevX = Cfg.ArenaLength + 1f + i * 0.8f;
                        u.Z = u.PrevZ = q.LaneZ + (i - (count - 1) * 0.5f) * 0.8f;
                    }
                    break;
            }
        }
    }
}
