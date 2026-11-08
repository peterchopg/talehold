using System;
using Talehold.Data;

namespace Talehold.Sim.Combat
{
    /// <summary>적 상태 (06 6.9 "적 AI").</summary>
    public enum EnemyState { Approach, PlaceLadder, Climb, OnWall, AttackGate, Inside, Retreat, Loot }

    /// <summary>적 하나의 상태 기계 상태.</summary>
    public sealed class EnemyBrain
    {
        public EnemyDef Def { get; }
        public EnemyState State { get; internal set; } = EnemyState.Approach;
        /// <summary>지금 상태가 끝나는 스텝(사다리·오르기·성벽 위 대기). 없으면 -1.</summary>
        public long StateUntil { get; internal set; } = -1;
        /// <summary>목표 구역 ID (성벽 구역 또는 성문).</summary>
        public string Zone { get; internal set; }
        /// <summary>목표 구역 진입 지점(사다리 지점 또는 성문 바깥 칸).</summary>
        public Tile Entry { get; internal set; }
        /// <summary>사다리 꼭대기 칸(성벽 구역만).</summary>
        public Tile LadderTop { get; internal set; }
        /// <summary>공격 중인 구조물.</summary>
        public Structure Structure { get; internal set; }
        /// <summary>사다리를 놓거나 오르는 중, 또는 퇴각 중: 공격하지 못한다.</summary>
        public bool Busy => State == EnemyState.PlaceLadder || State == EnemyState.Climb || State == EnemyState.Retreat;
        /// <summary>사다리를 올라 성벽 위로 왔다(퇴각할 때 그 사다리로 내려간다).</summary>
        public bool Climbed { get; internal set; }
        /// <summary>약탈 중이거나 약탈하러 가는 시설. 없으면 null.</summary>
        public string LootFacility { get; internal set; }
        /// <summary>퇴각 중 사다리 꼭대기로 가는 중.</summary>
        public bool RetreatViaLadder { get; internal set; }

        internal EnemyBrain(EnemyDef def) => Def = def;
    }

    /// <summary>
    /// 적 결정 (06 6.9 구현 규칙, EnemyDecisions 단계). 유닛 순서대로 상태를 진행한다.
    /// </summary>
    public sealed class EnemyAI : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            foreach (var u in battle.Units)
            {
                var e = u.Enemy;
                if (e == null || u.Down) continue;
                switch (e.State)
                {
                    case EnemyState.Approach: Approach(battle, u, e); break;
                    case EnemyState.PlaceLadder: PlaceLadder(battle, u, e); break;
                    case EnemyState.Climb: Climb(battle, u, e); break;
                    case EnemyState.OnWall: OnWall(battle, u, e); break;
                    case EnemyState.AttackGate: AttackGate(battle, u, e); break;
                    case EnemyState.Inside: Inside(battle, u, e); break;
                    case EnemyState.Retreat: Retreat(battle, u, e); break;
                    case EnemyState.Loot: Loot(battle, u, e); break;
                }
            }
        }

        /// <summary>목표 구역: 배치 인원 최소 → 진입 지점 A* 비용 최소 → 데이터 순서. 공성병은 성문.</summary>
        public static void ChooseTarget(BattleSim battle, BattleUnit u)
        {
            var e = u.Enemy;
            ZoneDef best = null;
            Tile bestEntry = default;
            int bestDeployed = int.MaxValue, bestCost = int.MaxValue;
            foreach (var z in battle.Map.Def.Zones)
            {
                bool gate = z.Kind == ZoneKinds.Gate;
                if (e.Def.GateOnly ? !gate : !(gate || z.Kind == ZoneKinds.Wall)) continue;
                if (!(gate ? GateEntry(battle, out var entry) : LadderEntry(battle, z, u.Position, out entry))) continue;
                var path = battle.Pathfinder.FindPath(u.Tile, entry);
                if (path == null) continue;
                int deployed = battle.Deployed(z);
                int cost = Fortress.Pathfinder.Cost(u.Tile, path);
                if (deployed < bestDeployed || (deployed == bestDeployed && cost < bestCost))
                {
                    best = z;
                    bestEntry = entry;
                    bestDeployed = deployed;
                    bestCost = cost;
                }
            }
            if (best == null) return;
            e.Zone = best.Id;
            e.Entry = bestEntry;
            if (best.Kind == ZoneKinds.Wall) e.LadderTop = NearestSlot(best, bestEntry);
            battle.MoveTo(u.Key, bestEntry);
        }

        static bool LadderEntry(BattleSim battle, ZoneDef wall, Vec2 from, out Tile entry)
        {
            entry = default;
            if (!battle.Map.Def.LadderPoints.TryGetValue(wall.Id, out var points) || points.Count == 0) return false;
            float best = float.MaxValue;
            foreach (var p in points)
            {
                var t = Tile.From(p);
                float d = Vec2.Distance(from, Vec2.Of(t));
                if (d < best) { best = d; entry = t; }
            }
            return true;
        }

        /// <summary>성문 통로 칸의 y+1 중 걸을 수 있는 첫 칸.</summary>
        static bool GateEntry(BattleSim battle, out Tile entry)
        {
            foreach (var p in battle.Map.Def.GatePassage)
            {
                var t = new Tile(p[0], p[1] + 1);
                if (battle.Grid.IsWalkable(t)) { entry = t; return true; }
            }
            entry = default;
            return false;
        }

        static Tile NearestSlot(ZoneDef wall, Tile from)
        {
            Tile best = Tile.From(wall.Slots[0]);
            float bestD = float.MaxValue;
            foreach (var s in wall.Slots)
            {
                var t = Tile.From(s);
                float d = Vec2.Distance(Vec2.Of(from), Vec2.Of(t));
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        static void Approach(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            if (!e.Def.Climbs && !e.Def.GateOnly)
            {
                // 궁수: 사거리 안 주민을 쏘고 멈춘다. 성벽을 넘지 않는다.
                var target = NearestResident(battle, u, u.Profile.Weapon.Range);
                u.Target = target?.Key;
                if (target != null) { Stop(u); return; }
                if (!u.Moving && e.Zone != null && !AtEntry(u, e)) battle.MoveTo(u.Key, e.Entry);
                return;
            }
            if (e.Zone == null || u.Moving) return;
            if (!AtEntry(u, e))
            {
                battle.MoveTo(u.Key, e.Entry); // 분리에 밀려 멈췄으면 다시 간다
                return;
            }
            var zone = battle.Map.Def.Zones.Find(z => z.Id == e.Zone);
            if (zone.Kind == ZoneKinds.Gate)
            {
                Enter(e, EnemyState.AttackGate, -1);
                e.Structure = Structure.Gate;
                if (battle.GateOpen) GoInside(battle, u, e);
                return;
            }
            if (battle.HasLadder(e.Entry)) StartClimb(battle, e);
            else Enter(e, EnemyState.PlaceLadder, battle.StepCount + battle.StepsFor(battle.Balance.Enemy.LadderPlaceSeconds * battle.LadderTimeMultiplier));
        }

        /// <summary>진입 지점 칸 중심에서 1타일 안(무리가 서로 밀어도 도착으로 본다).</summary>
        static bool AtEntry(BattleUnit u, EnemyBrain e) => Vec2.Distance(u.Position, Vec2.Of(e.Entry)) <= 1f;

        static void PlaceLadder(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            u.Target = null;
            if (battle.StepCount < e.StateUntil) return;
            battle.PlaceLadder(e.Entry);
            StartClimb(battle, e);
        }

        static void StartClimb(BattleSim battle, EnemyBrain e) =>
            Enter(e, EnemyState.Climb, battle.StepCount + battle.StepsFor(battle.Balance.Enemy.ClimbSeconds * battle.LadderTimeMultiplier));

        static void Climb(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            u.Target = null;
            if (battle.StepCount < e.StateUntil) return;
            u.Position = Vec2.Of(e.LadderTop);
            e.Climbed = true;
            Enter(e, EnemyState.OnWall, -1);
            OnWall(battle, u, e); // 오른 스텝부터 성벽 위 판정(4초를 정확히 센다)
        }

        static void OnWall(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            var target = NearestResident(battle, u, battle.Balance.Enemy.WallEngageRange);
            if (target != null)
            {
                e.StateUntil = -1;
                Engage(battle, u, target);
                return;
            }
            u.Target = null;
            if (e.StateUntil < 0) e.StateUntil = battle.StepCount + battle.StepsFor(battle.Balance.Enemy.WallDescendSeconds);
            else if (battle.StepCount >= e.StateUntil) GoInside(battle, u, e);
        }

        static void AttackGate(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            u.Target = null;
            if (battle.GateOpen) GoInside(battle, u, e);
        }

        static void GoInside(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            battle.EnemiesEnteredTown = true;
            Enter(e, EnemyState.Inside, -1);
            e.Structure = Structure.None;
            Inside(battle, u, e);
        }

        static void Inside(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            var target = NearestResident(battle, u, battle.Balance.Enemy.InsideEngageRange);
            if (target != null)
            {
                e.Structure = Structure.None;
                Engage(battle, u, target);
                return;
            }
            u.Target = null;
            if (e.Def.Loots && GoLoot(battle, u, e)) return; // 약탈 (06 6.10) → 성채
            if (battle.InKeep(u.Tile))
            {
                Stop(u);
                e.Structure = Structure.Keep;
                return;
            }
            e.Structure = Structure.None;
            if (!u.Moving && battle.Map.Def.Workplaces.TryGetValue("keep", out var keep) && keep.Count > 0)
                battle.MoveTo(u.Key, Tile.From(keep[0]));
        }

        /// <summary>약탈할 시설로 간다(가장 가까운 곳, 같으면 데이터 순서). 1타일 안이면 약탈 시작. 갈 곳이 없으면 false.</summary>
        static bool GoLoot(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            LootFacilityDef best = null;
            Tile bestAt = default;
            float bestD = float.MaxValue;
            foreach (var f in battle.Balance.Loot.Facilities)
            {
                if (!battle.Loot.Lootable(f)) continue;
                var at = Tile.From(battle.Map.Def.Workplaces[f.Id][0]);
                float d = Vec2.Distance(u.Position, Vec2.Of(at));
                if (d < bestD) { bestD = d; best = f; bestAt = at; }
            }
            if (best == null) { e.LootFacility = null; return false; }
            e.LootFacility = best.Id;
            e.Structure = Structure.None;
            if (bestD <= 1f)
            {
                u.StopMoving();
                Enter(e, EnemyState.Loot, battle.StepCount + battle.StepsFor(battle.Balance.Loot.Seconds));
                return true;
            }
            if (u.Destination != bestAt && !battle.MoveTo(u.Key, bestAt)) { e.LootFacility = null; return false; }
            return true;
        }

        /// <summary>약탈 중: 4타일 안 주민이 오면 싸우고, 10초가 차면 빼앗는다.</summary>
        static void Loot(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            var target = NearestResident(battle, u, battle.Balance.Enemy.InsideEngageRange);
            if (target != null)
            {
                Enter(e, EnemyState.Inside, -1);
                Engage(battle, u, target);
                return;
            }
            u.Target = null;
            if (battle.StepCount < e.StateUntil) return;
            var f = battle.Balance.Loot.Facilities.Find(x => x.Id == e.LootFacility);
            if (f != null && battle.Loot.Lootable(f)) battle.Loot.Raid(f);
            Enter(e, EnemyState.Inside, -1);
            Inside(battle, u, e);
        }

        /// <summary>사기 붕괴 (06 6.9): 되돌아오지 않는 퇴각.</summary>
        public static void StartRetreat(BattleSim battle, BattleUnit u)
        {
            var e = u.Enemy;
            // 퇴각 시한: 그 안에 빠지지 못하면(길이 막힘) 빠진 것으로 본다 (06 6.9 구현 규칙)
            Enter(e, EnemyState.Retreat, battle.StepCount + battle.StepsFor(battle.Balance.Morale.RetreatEscapeSeconds));
            e.Structure = Structure.None;
            u.Target = null;
            u.StopMoving();
            Retreat(battle, u, e);
        }

        static void Escape(BattleUnit u)
        {
            u.StopMoving();
            u.Escaped = true;
            u.Down = true; // 맵에서 빠진다(처치 아님)
        }

        static void Retreat(BattleSim battle, BattleUnit u, EnemyBrain e)
        {
            u.Target = null;
            if (e.StateUntil >= 0 && battle.StepCount >= e.StateUntil) { Escape(u); return; } // 퇴각 시한
            if (e.RetreatViaLadder)
            {
                if (Vec2.Distance(u.Position, Vec2.Of(e.LadderTop)) <= 0.5f)
                {
                    u.Position = Vec2.Of(e.Entry); // 사다리로 내려간다
                    u.StopMoving();
                    e.RetreatViaLadder = false;
                }
                else if (!u.Moving) battle.MoveTo(u.Key, e.LadderTop);
                return;
            }
            Tile? exit = null;
            float best = float.MaxValue;
            foreach (var t in battle.Exits())
            {
                float d = Vec2.Distance(u.Position, Vec2.Of(t));
                if (d < best) { best = d; exit = t; }
            }
            if (!exit.HasValue) { Escape(u); return; }
            if (best <= 1f) { Escape(u); return; }
            if (u.Moving && u.Destination == exit) return;
            if (!battle.MoveTo(u.Key, exit.Value) && e.Climbed) e.RetreatViaLadder = true; // 성 안에 갇힘: 사다리로
        }

        /// <summary>대상이 사거리 밖이면 대상 칸으로(칸이 바뀌었을 때만 다시), 안이면 멈춘다.</summary>
        static void Engage(BattleSim battle, BattleUnit u, BattleUnit target)
        {
            u.Target = target.Key;
            if (Vec2.Distance(u.Position, target.Position) <= u.Profile.Weapon.Range) { Stop(u); return; }
            if (u.Destination != target.Tile) battle.MoveTo(u.Key, target.Tile);
        }

        static BattleUnit NearestResident(BattleSim battle, BattleUnit u, float range)
        {
            BattleUnit best = null;
            float bestD = float.MaxValue;
            foreach (var o in battle.Units)
            {
                if (o.Key.Side != BattleSide.Resident || o.Down) continue;
                float d = Vec2.Distance(u.Position, o.Position);
                if (d <= range && d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        static void Stop(BattleUnit u)
        {
            u.Path.Clear();
            u.PathIndex = 0;
            u.Destination = null;
        }

        static void Enter(EnemyBrain e, EnemyState state, long until)
        {
            e.State = state;
            e.StateUntil = until;
        }
    }
}
