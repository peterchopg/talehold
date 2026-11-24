using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 경로 B (12.7): 의미 있는 결정의 원인. 선택된 행동 점수에 +로 기여한 요인의 출처를 원인 사실로 바꾼다.
    /// share = 요인 delta / 양(+) 요인 delta 합. 장부 출처는 상위 기여자 2개에 나눈다.
    /// </summary>
    public static class DecisionCauses
    {
        public static List<CauseCandidate> Build(World world, Character c, ActionScore chosen, ActionDef def)
        {
            var result = new List<CauseCandidate>();
            float positive = 0f;
            foreach (var f in chosen.Factors)
                if (f.Delta > 0f) positive += f.Delta;
            if (positive <= 0f) return result;

            long now = world.Clock.Tick;
            foreach (var f in chosen.Factors)
            {
                if (f.Delta <= 0f) continue;
                float share = f.Delta / positive;
                var r = f.Ref;
                switch (r.Type)
                {
                    case SourceType.Ledger:
                        var owner = r.OwnerId == c.Id.Value ? c : world.Characters.Get(new CharacterId(r.OwnerId));
                        TrackedValue tracked;
                        if (Social.RelationLedgerKey.Is(r.Key))
                        {
                            var (to, axis) = Social.RelationLedgerKey.Decode(r.Key);
                            tracked = world.Relations.Get(new CharacterId(r.OwnerId), new CharacterId(to))?.Axis(axis);
                        }
                        else tracked = owner?.Tracked(r.Key);
                        if (tracked == null) break;
                        int sign = DirectionOf(def, f) ;
                        foreach (var (entry, s) in tracked.Ledger.TopContributors(2, sign, now))
                            result.Add(new CauseCandidate(entry, CauseKind.Motive, share * s, f.LabelKey));
                        break;
                    case SourceType.Command:
                        result.Add(new CauseCandidate(new EntryId(r.Key), CauseKind.Command, share, f.LabelKey));
                        break;
                    case SourceType.Motive: // 동기 가산: 그 동기를 만든 사실 (04 4.15 단계 11)
                        if (r.Key != 0) result.Add(new CauseCandidate(new EntryId(r.Key), CauseKind.Motive, share, f.LabelKey));
                        break;
                    // Memory·MoodFactor는 그 시스템(기억 W4)이 사실 ID를 Key로 넘길 때 붙인다.
                    // Trait(타고난 특성), Need, None은 링크 없음 — 라벨만 (12.7 표).
                }
            }
            return result;
        }

        /// <summary>
        /// 자리 요인의 원인 (15.3): 양(+)의 관계 요인(seat.near)은 나→이웃 호감 장부의 상위 기여자를 원인 후보로.
        /// share는 자리 요인끼리 나눈 몫의 절반(행동 점수 요인보다 약하게).
        /// </summary>
        public static List<CauseCandidate> Seat(World world, Character c, Fortress.SeatChoice choice)
        {
            var result = new List<CauseCandidate>();
            if (choice == null) return result;
            float positive = 0f;
            foreach (var f in choice.Factors) if (f.Delta > 0f && f.Kind == FactorKind.Relation) positive += f.Delta;
            if (positive <= 0f) return result;
            long now = world.Clock.Tick;
            foreach (var f in choice.Factors)
            {
                if (f.Delta <= 0f || f.Kind != FactorKind.Relation || f.Ref.Type != SourceType.Ledger || !Social.RelationLedgerKey.Is(f.Ref.Key)) continue;
                var (to, axis) = Social.RelationLedgerKey.Decode(f.Ref.Key);
                var tracked = world.Relations.Get(c.Id, new CharacterId(to))?.Axis(axis);
                if (tracked == null) continue;
                float share = 0.5f * f.Delta / positive;
                foreach (var (entry, s) in tracked.Ledger.TopContributors(2, 1, now))
                    result.Add(new CauseCandidate(entry, CauseKind.Motive, share * s, f.LabelKey));
            }
            return result;
        }

        /// <summary>04 4.11: 곡선이 inverse면 값을 깎은 기여자(−), 그 밖에는 올린 기여자(+).</summary>
        static int DirectionOf(ActionDef def, ScoreFactor f)
        {
            foreach (var cons in def.Considerations)
                if ("input." + cons.Input == f.LabelKey)
                    return cons.Curve == CurveIds.Inverse ? -1 : 1;
            return 1;
        }

        /// <summary>12.9: 선택된 행동에 1 미만의 특성 배수가 걸려 있었는데도 선택됨.</summary>
        public static bool IsCounterTrait(Character c, ActionDef def, IReadOnlyDictionary<string, TraitDef> traits)
        {
            foreach (var t in c.Traits)
                if (traits.TryGetValue(t, out var td) && td.ActionMultipliers.TryGetValue(def.Id, out var m) && m < 1f)
                    return true;
            return false;
        }
    }
}
