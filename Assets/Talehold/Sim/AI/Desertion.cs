using System;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 탈영 1단계 (04 단계 9c, 03 3.17 탈영의 반응, 2026-11-30): 성문까지 걸어간 주민이 요새를 떠난다.
    /// 떠남은 사실 Deserted(원인 = 탈영 결정)로 남고, 떠난 사람과의 관계로 반응이 갈린다.
    /// 친구의 슬픔 동기는 motives.json이 이 사실을 읽어 만든다. 목격·설득은 2단계.
    /// </summary>
    public static class Desertion
    {
        public const string Kind = "Deserted";

        /// <summary>떠나는 칸: 성문 구역의 fallback 칸. 성문이 없으면 null.</summary>
        public static Tile? GateTile(World world)
        {
            var gate = world.Map?.Def.Zones.Find(z => z.Kind == ZoneKinds.Gate);
            return gate?.Fallback == null ? (Tile?)null : Tile.From(gate.Fallback);
        }

        /// <summary>성문 칸이나 바로 곁(한 칸 안)에 서 있나.</summary>
        public static bool AtGate(World world, Character c)
        {
            var g = GateTile(world);
            return g.HasValue && Math.Abs(c.Position.X - g.Value.X) <= 1 && Math.Abs(c.Position.Y - g.Value.Y) <= 1;
        }

        /// <summary>요새를 떠난다: 상태 Deserted, 사실 기록, 반응. 원인 = 탈영을 고른 결정 사실(있으면).</summary>
        public static LogEntry Leave(World world, GameData data, Character c, EntryId decision)
        {
            var b = data.Balance.Desertion;
            long now = world.Clock.Tick;
            c.Move.Clear();
            world.Map?.Seats.Release(c.Id);
            if (c.Action != null) c.Action.Completed = true;
            c.Activity = Activity.Idle;
            c.Status = CharacterStatus.Deserted;
            var causes = decision.IsValid ? new[] { new CauseCandidate(decision, CauseKind.Trigger, 1f) } : null;
            var fact = world.Log.Record(now, LogType.StateChange, Kind, b.Importance, new[] { c.Id }, causes,
                textKey: "log.desert." + Kind, textArgs: new[] { c.Name });
            React(world, data, c, fact.Id, now);
            return fact;
        }

        /// <summary>남은 사람의 반응 (03 3.17): 친구는 "친구가 떠남"(떠난 사람마다 쌓임), 적대·숙적은 "눈엣가시가 사라짐".</summary>
        static void React(World world, GameData data, Character gone, EntryId fact, long now)
        {
            var b = data.Balance.Desertion;
            var friendMood = b.FriendMoodFactor == null ? null : data.MoodFactors.Find(f => f.Id == b.FriendMoodFactor);
            var enemyMood = b.EnemyMoodFactor == null ? null : data.MoodFactors.Find(f => f.Id == b.EnemyMoodFactor);
            foreach (var other in world.Characters.Present().Where(o => o != gone && o.Status == CharacterStatus.Active).OrderBy(o => o.Id.Value))
            {
                string label = world.Relations.Get(other.Id, gone.Id)?.Label;
                if (label == null) continue;
                float race = data.Races.Find(r => r.Id == other.RaceId)?.MoodFactorMultiplier ?? 1f;
                if (friendMood != null && b.FriendLabels.Contains(label)) other.MoodFactors.Add(friendMood, now, race, gone.Id.Value, fact);
                else if (enemyMood != null && b.EnemyLabels.Contains(label)) other.MoodFactors.Add(enemyMood, now, race, 0, fact);
            }
        }
    }
}
