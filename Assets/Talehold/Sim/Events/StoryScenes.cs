using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Events
{
    /// <summary>
    /// 이야기 장면 (17.13): 스토리렛이 나면 배역이 그 장면을 잠깐 몸으로 한다(다가가 말하기·잔 부딪치기·곳간에서 몰래 먹기).
    /// 행동은 actions.json의 scene 범주(점수 경쟁 없음)이고, 시작한 행동의 결정 사실은 그 이야기다(정보창 "지금" → 왜?).
    /// 배역 하나라도 할 수 없으면(생활 단계가 아님·자리에 없음·중상 이상·상호작용 중·잠, 단 wake면 깨운다, 성주의 자리 행동 중, 24.4) 장면 전체를 건너뛴다.
    /// 한 사람만 움직이면 장면이 깨지기 때문이다. 문장·말풍선은 그래도 남는다.
    /// </summary>
    public static class StoryScenes
    {
        /// <summary>trigger: 계기 사실(onFact). 성주의 자리 행동 중인 배역은 그 식탁에서 난 일이 계기일 때만 장면을 한다 (24.4).</summary>
        public static bool Play(World world, GameData data, StoryletDef s, IReadOnlyDictionary<string, Character> roles, EntryId story, LogEntry trigger = null)
        {
            if (world.Run.Phase != RunPhase.Life) return false;
            return PlayNow(world, data, s, roles, story, trigger);
        }

        static bool PlayNow(World world, GameData data, StoryletDef s, IReadOnlyDictionary<string, Character> roles, EntryId story, LogEntry trigger)
        {
            if (s.Scene.Count == 0) return false;
            long now = world.Clock.Tick;
            foreach (var sc in s.Scene)
            {
                if (!roles.TryGetValue(sc.Role, out var c) || !Ready(c, now, sc.Wake) || Lord.Occasions.KeepsFromScene(world, c, trigger)) return false;
                if (sc.Target != null && (!roles.TryGetValue(sc.Target, out var t) || t.Status != CharacterStatus.Active)) return false;
            }
            foreach (var sc in s.Scene)
            {
                var c = roles[sc.Role];
                var def = data.Actions.First(a => a.Id == sc.Action);
                CharacterId? target = sc.Target != null ? roles[sc.Target].Id : (CharacterId?)null;
                string previous = c.Action?.Def.Id;
                var state = LifeActionSystem.Start(world, c, def, data, target);
                state.DecisionFact = story;
                world.Raise(new ActionStarted(c.Id, def.Id, previous, StartReason.Interrupted));
            }
            return true;
        }

        /// <summary>
        /// 생활 단계가 아닐 때(전투 중) 난 이야기의 장면을 생활로 돌아온 뒤 한다 (17.13). 기한(scenePendingHours)이 지나면 버린다.
        /// 한 번 시도한 장면은 할 수 없어도 다시 기다리지 않는다.
        /// </summary>
        public sealed class Pending
        {
            readonly List<(StoryletDef def, Dictionary<string, Character> roles, EntryId fact, long until)> _items =
                new List<(StoryletDef, Dictionary<string, Character>, EntryId, long)>();

            public int Count => _items.Count;

            /// <summary>대기 중인 장면, 들어온 순서 (상태 해시, 08 8.5).</summary>
            internal IEnumerable<(StoryletDef def, Dictionary<string, Character> roles, EntryId fact, long until)> Items => _items;

            public void Add(StoryletDef def, IReadOnlyDictionary<string, Character> roles, EntryId fact, long until) =>
                _items.Add((def, roles.ToDictionary(kv => kv.Key, kv => kv.Value), fact, until));

            /// <summary>생활 단계면 기한 안의 장면을 들어온 순서대로 한다. 한 장면이 사람을 잡으면 뒤 장면은 그 사람이 바빠 건너뛸 수 있다.</summary>
            public void Flush(World world, GameData data, bool life)
            {
                if (!life || _items.Count == 0) return;
                long now = world.Clock.Tick;
                foreach (var (def, roles, fact, until) in _items)
                    if (now <= until) PlayNow(world, data, def, roles, fact, null);
                _items.Clear();
            }
        }

        static bool Ready(Character c, long now, bool wake) =>
            c.Status == CharacterStatus.Active
            && c.Injury != InjuryLevel.Severe && c.Injury != InjuryLevel.Dying
            && c.BusyUntilTick <= now
            && (wake || c.Activity != Activity.Sleeping);
    }
}
