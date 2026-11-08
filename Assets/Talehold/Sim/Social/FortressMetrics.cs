using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Social
{
    /// <summary>
    /// 요새 단위 지표 캐시 (05 5.6). 계산값이라 장부가 없다. 원인은 구성 요소(주민 기분·충성, 방향 관계)의 장부를 따라간다(12.6).
    /// </summary>
    public sealed class FortressMetrics
    {
        /// <summary>마지막 계산 틱. 아직 계산 전이면 -1.</summary>
        public long ComputedTick { get; internal set; } = -1;
        /// <summary>요새 분위기: Active 주민 기분 평균.</summary>
        public float Mood { get; internal set; }
        /// <summary>결속도: 친구 이상 라벨인 방향 쌍 / 전체 방향 쌍 × 100.</summary>
        public float Cohesion { get; internal set; }
        /// <summary>성주 지지도: Active 주민 충성 평균.</summary>
        public float Support { get; internal set; }
        /// <summary>종족 긴장도: 서로 다른 종족 방향 쌍의 호감 평균 × -1. 그런 쌍이 없으면 0.</summary>
        public float RaceTension { get; internal set; }
    }

    /// <summary>요새 지표 계산 (05 5.6 구현 규칙, 틱 7단계 정시).</summary>
    public sealed class FortressMetricsSystem : ITickSystem
    {
        readonly HashSet<string> _cohesionLabels;

        public FortressMetricsSystem(GameData data)
        {
            _cohesionLabels = new HashSet<string>(data.Balance.Relations.CohesionLabels);
        }

        public void Tick(World world) => Compute(world);

        public void Compute(World world)
        {
            var m = world.Metrics;
            var active = Active(world);
            m.Mood = active.Count == 0 ? 0f : (float)active.Average(c => (double)c.Mood);
            m.Support = active.Count == 0 ? 0f : (float)active.Average(c => (double)c.Loyalty);

            var pairs = DirectedPairs(world).ToList();
            m.Cohesion = pairs.Count == 0 ? 0f : CohesionPairs(world).Count() * 100f / pairs.Count;

            var mixed = RaceTensionPairs(world).ToList();
            m.RaceTension = mixed.Count == 0 ? 0f : -(float)mixed.Average(r => (double)r.Affinity.Value);
            m.ComputedTick = world.Clock.Tick;
        }

        // ---------- 구성 요소 ([왜?]가 따라갈 대상) ----------

        public static List<Character> Active(World world) =>
            world.Characters.Present().Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList();

        /// <summary>두 사람 모두 Active인 방향 관계, (From, To) ID 순.</summary>
        public static IEnumerable<Relation> DirectedPairs(World world)
        {
            var active = Active(world);
            foreach (var a in active)
            foreach (var b in active)
            {
                if (a.Id == b.Id) continue;
                var r = world.Relations.Get(a.Id, b.Id);
                if (r != null) yield return r;
            }
        }

        /// <summary>결속도에 세는 방향 관계 (친구 이상 라벨).</summary>
        public IEnumerable<Relation> CohesionPairs(World world) =>
            DirectedPairs(world).Where(r => r.Label != null && _cohesionLabels.Contains(r.Label));

        /// <summary>종족 긴장도에 세는 방향 관계 (서로 다른 종족).</summary>
        public static IEnumerable<Relation> RaceTensionPairs(World world) =>
            DirectedPairs(world).Where(r => world.Characters.Get(r.From).RaceId != world.Characters.Get(r.To).RaceId);
    }
}
