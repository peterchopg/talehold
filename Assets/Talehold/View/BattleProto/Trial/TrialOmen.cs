using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Sim.Core;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 전투 시작의 운명 판정: 카드 OmenDrawCount장을 엎어 놓고 한 장 고르기 → 기세 주사위 굴리기.
    /// 행운아는 주사위를 한 번 다시 굴릴 수 있고, 과적재 도박이 있으면 주사위를 더 굴려 높은 것만 쓴다.
    /// 결과는 Effects(카드 + 주사위 구간)로 남고, 시험의 장(TrialSim.ApplyOmen)이나 부대 지도전(교전마다)이 적용한다.
    /// 자체 난수 스트림을 써서 다른 판정 순서를 흔들지 않는다.
    /// </summary>
    public sealed class OmenDraw
    {
        readonly TrialConfig _cfg;
        public TrialConfig Cfg => _cfg;
        readonly Pcg32 _rng;
        public readonly List<TrialOmenCardDef> Cards = new List<TrialOmenCardDef>();
        public int Chosen { get; private set; } = -1;
        public int[] Dice { get; private set; }
        /// <summary>합계에 쓴 주사위(도박이면 높은 것만). 표시용으로 Dice와 따로.</summary>
        public int Total { get; private set; }
        public TrialDiceBand Band { get; private set; }
        public string LuckyName { get; }
        public bool Gambler { get; }
        public bool Rerolled { get; private set; }

        public TrialOmenCardDef Card => Chosen >= 0 && Chosen < Cards.Count ? Cards[Chosen] : null;
        public bool Rolled => Dice != null;
        public bool Resolved => Chosen >= 0 && Rolled;
        public bool CanReroll => Rolled && !Rerolled && LuckyName != null;

        public OmenDraw(TrialConfig cfg, ulong seed, string luckyName, bool gambler)
        {
            _cfg = cfg;
            _rng = new Pcg32(seed, 4242);
            LuckyName = luckyName;
            Gambler = gambler;
            var pool = cfg.OmenCards.Where(c => c.Weight > 0f).ToList();
            int n = Math.Min(Math.Max(1, cfg.OmenDrawCount), pool.Count);
            for (int i = 0; i < n; i++) // 겹치지 않게 무게로 뽑는다
            {
                float total = pool.Sum(c => c.Weight);
                float r = (float)_rng.NextDouble() * total;
                int k = 0;
                while (k < pool.Count - 1 && r >= pool[k].Weight) { r -= pool[k].Weight; k++; }
                Cards.Add(pool[k]);
                pool.RemoveAt(k);
            }
        }

        public void ChooseCard(int index)
        {
            if (Chosen >= 0 || index < 0 || index >= Cards.Count) return;
            Chosen = index;
        }

        public int[] Roll()
        {
            if (Rolled && !CanReroll) return Dice;
            int count = Math.Max(1, _cfg.DiceCount) + (Gambler ? Math.Max(0, _cfg.GamblerExtraDice) : 0);
            var dice = new int[count];
            for (int i = 0; i < count; i++) dice[i] = 1 + _rng.NextInt(Math.Max(2, _cfg.DiceSides));
            Dice = dice;
            Total = dice.OrderByDescending(d => d).Take(Math.Max(1, _cfg.DiceCount)).Sum();
            Band = _cfg.DiceBands.FirstOrDefault(b => Total >= b.Min && Total <= b.Max);
            return Dice;
        }

        /// <summary>행운아가 한 번 다시 굴린다.</summary>
        public int[] Reroll()
        {
            if (!CanReroll) return Dice;
            Rerolled = true;
            Dice = null;
            return Roll();
        }

        /// <summary>사람이 고르지 않을 때(헤드리스·자동): 첫 장, 한 번 굴리고, 나쁘면 행운아가 다시.</summary>
        public void AutoResolve()
        {
            if (Chosen < 0) ChooseCard(0);
            if (!Rolled) Roll();
            if (CanReroll && Band != null && Band.Effects.Any(IsBadForUs)) Reroll();
        }

        public IEnumerable<TrialOmenEffect> Effects =>
            (Card?.Effects ?? Enumerable.Empty<TrialOmenEffect>()).Concat(Band?.Effects ?? Enumerable.Empty<TrialOmenEffect>());

        public static bool IsBadForUs(TrialOmenEffect e)
        {
            bool ally = e.Target != "enemy";
            switch (e.Kind)
            {
                case "atk": case "morale": case "heal": return ally ? e.Power < 0f : e.Power > 0f;
                case "taken": return ally ? e.Power > 0f : e.Power < 0f;
                case "hurt": case "stun": return ally;
                default: return false;
            }
        }

        /// <summary>효과 한 줄 글: "아군 공격 +15% (20초)".</summary>
        public static string Describe(TrialOmenEffect e)
        {
            string who = e.Target == "enemy" ? "적" : "아군";
            string secs = e.Seconds > 0f ? $" ({e.Seconds:0}초)" : "";
            int pct = (int)Math.Round(Math.Abs(e.Power) * 100f);
            string sign = e.Power >= 0f ? "+" : "−";
            switch (e.Kind)
            {
                case "atk": return $"{who} 공격 {sign}{pct}%{secs}";
                case "taken": return $"{who} 받는 피해 {sign}{pct}%{secs}";
                case "morale": return $"{who} 사기 {sign}{Math.Abs(e.Power):0}";
                case "heal": return $"{who} 체력 {pct}% 회복";
                case "hurt": return $"{who} 체력 {pct}% 피해";
                case "stun": return $"{who} {e.Power:0.#}초 기절";
                default: return e.Kind;
            }
        }
    }

    public sealed partial class TrialSim
    {
        /// <summary>참이면 시험의 장 자체의 운명 판정을 하지 않는다(부대 지도전 교전: 지도 쪽 운명을 따로 적용).</summary>
        public bool NoOmen;
        public OmenDraw Omen { get; private set; }
        bool _omenApplied;

        void DrawOmen()
        {
            if (NoOmen || Cfg.OmenCards.Count == 0) return;
            var allies = Units.Where(u => u.Side == 0 && !u.Summoned).ToList();
            var lucky = allies.FirstOrDefault(u => u.Has("lucky"));
            Omen = new OmenDraw(Cfg, (ulong)_rng.NextUInt() << 16 ^ 0x5bd1e995UL, lucky?.Name, allies.Any(u => u.Has("gambler")));
        }

        /// <summary>Commit에서: 운명 판정을 끝내고(안 했으면 자동) 효과를 적용한다.</summary>
        void ApplyOmen()
        {
            if (Omen == null || _omenApplied) return;
            _omenApplied = true;
            Omen.AutoResolve();
            var j = Card($"운명 · {Omen.Card?.Name} / 기세 {Omen.Band?.Name}", "omen");
            if (Omen.Card != null) j.Lines.Add(("카드", $"{Omen.Card.Name} — {string.Join(", ", Omen.Card.Effects.Select(OmenDraw.Describe))}"));
            j.Lines.Add(("주사위", $"{string.Join(" ", Omen.Dice)} = {Omen.Total}{(Omen.Gambler ? " (도박: 높은 것만)" : "")}{(Omen.Rerolled ? $" · {Omen.LuckyName}가 다시 굴림" : "")}"));
            j.Result = Omen.Band != null ? $"{Omen.Band.Name} — {(Omen.Band.Effects.Count == 0 ? "변화 없음" : string.Join(", ", Omen.Band.Effects.Select(OmenDraw.Describe)))}" : null;
            ApplyEffects(Omen.Effects, "운명");
            var speaker = Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (speaker != null) Say(speaker, Omen.Effects.Any(OmenDraw.IsBadForUs) && !Omen.Effects.Any(e => !OmenDraw.IsBadForUs(e)) ? "omen_bad" : "omen_good", null, 1f, true);
        }

        /// <summary>운명 효과들을 지금 적용한다(시간 효과는 지금부터 seconds초).</summary>
        public void ApplyEffects(IEnumerable<TrialOmenEffect> effects, string source)
        {
            foreach (var e in effects)
            {
                int side = e.Target == "enemy" ? 1 : 0;
                foreach (var u in Units.Where(u => u.Side == side && u.Alive && !u.Summoned).ToList())
                {
                    switch (e.Kind)
                    {
                        case "atk": u.BuffAtk = e.Power; u.BuffUntil = Time + Math.Max(1f, e.Seconds); break;
                        case "taken": u.TakenMod = e.Power; u.TakenUntil = Time + Math.Max(1f, e.Seconds); break;
                        case "morale": u.Morale = Math.Max(0f, u.Morale + e.Power); break;
                        case "heal": DoHeal(u, u.MaxHp * e.Power); break;
                        case "hurt": Damage(null, u, u.MaxHp * e.Power + u.Def * Cfg.DefenseFactor, source); break;
                        case "stun": u.StunUntil = Math.Max(u.StunUntil, Time + e.Power); break;
                    }
                }
            }
        }
    }
}
