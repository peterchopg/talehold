using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;

namespace Talehold.View.BattleProto
{
    /// <summary>전선 하나: 접근로 → 그 앞을 지키는 구역(성벽·성문). 축은 성채 가운데에서 구역 쪽(바깥).</summary>
    public sealed class FrontDef
    {
        public string Approach;
        public string Zone;
        /// <summary>구역 슬롯의 가운데(타일 좌표). 횡 화면의 기준점(0).</summary>
        public Vec2 Wall;
        /// <summary>바깥 방향 단위 벡터. 횡 화면에서 오른쪽(적이 오는 쪽).</summary>
        public Vec2 Out;
        /// <summary>Out에 수직인 단위 벡터. 횡 화면의 앞뒤 깊이.</summary>
        public Vec2 Side;
    }

    /// <summary>전선 하나의 지금 상태 (View 표시용).</summary>
    public sealed class FrontStatus
    {
        public FrontDef Front;
        public int Allies, AlliesUp, Enemies, EnemiesUp;
        /// <summary>서 있는 적이 성벽선(WallContact)이나 이 전선의 아군(AllyContact)에 붙었다.</summary>
        public bool Engaged;
    }

    /// <summary>
    /// 전투 프로토타입(1 전선 교전 씬, 2 실시간 전장)이 같이 쓰는 전선 분류. 순수 C#, Sim을 읽기만 한다.
    /// 전선은 맵 데이터(접근로·구역)에서 만든다: 접근로마다 가장 가까운 성벽·성문 구역.
    /// </summary>
    public static class BattleFronts
    {
        /// <summary>적이 성벽선에서 이만큼 안으로 붙으면 교전 (첫 맵은 적이 성벽 4칸 앞에서 나타난다).</summary>
        public const float WallContact = 1.5f;
        /// <summary>적이 이 전선의 아군에게 이만큼 붙으면 교전.</summary>
        public const float AllyContact = 3f;

        public static Vec2 KeepCenter(MapDef def)
        {
            var a = def.Keep?.Area;
            if (a == null || a.Count < 2) return def.Spawn != null ? new Vec2(def.Spawn[0], def.Spawn[1]) : new Vec2(0f, 0f);
            return new Vec2((a[0][0] + a[1][0]) * 0.5f, (a[0][1] + a[1][1]) * 0.5f);
        }

        public static List<FrontDef> Build(MapDef def)
        {
            var center = KeepCenter(def);
            var zones = def.Zones.Where(z => (z.Kind == ZoneKinds.Wall || z.Kind == ZoneKinds.Gate) && z.Slots.Count > 0).ToList();
            var fronts = new List<FrontDef>();
            foreach (var kv in def.Approaches.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (kv.Value == null || kv.Value.Count == 0) continue;
                var inner = kv.Value.Select(p => new Vec2(p[0], p[1])).OrderBy(p => Vec2.Distance(p, center)).First();
                ZoneDef zone = null;
                float best = float.MaxValue;
                foreach (var z in zones)
                {
                    float d = Vec2.Distance(Centroid(z), inner);
                    if (d < best) { best = d; zone = z; }
                }
                var wall = zone != null ? Centroid(zone) : inner;
                var axis = Normalize(wall - center);
                if (axis.Length < 1e-4f) axis = Normalize(inner - center);
                fronts.Add(new FrontDef { Approach = kv.Key, Zone = zone?.Id, Wall = wall, Out = axis, Side = new Vec2(-axis.Y, axis.X) });
            }
            return fronts;
        }

        static Vec2 Centroid(ZoneDef z)
        {
            float x = 0f, y = 0f;
            foreach (var s in z.Slots) { x += s[0]; y += s[1]; }
            return new Vec2(x / z.Slots.Count, y / z.Slots.Count);
        }

        static Vec2 Normalize(Vec2 v)
        {
            float l = v.Length;
            return l < 1e-6f ? new Vec2(0f, 0f) : new Vec2(v.X / l, v.Y / l);
        }

        static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

        /// <summary>그 유닛의 전선: 주민은 배치 구역이 전선 구역이면 그 전선, 아니면 성채에서 본 방향이 가장 가까운 전선.</summary>
        public static FrontDef FrontOf(IReadOnlyList<FrontDef> fronts, Vec2 center, BattleUnit u)
        {
            if (fronts.Count == 0) return null;
            if (u.Key.Side == BattleSide.Resident && u.Zone != null)
                foreach (var f in fronts) if (f.Zone == u.Zone) return f;
            var dir = Normalize(u.Position - center);
            FrontDef best = fronts[0];
            float bestDot = float.MinValue;
            foreach (var f in fronts)
            {
                float d = Dot(dir, f.Out);
                if (d > bestDot) { bestDot = d; best = f; }
            }
            return best;
        }

        /// <summary>횡 화면 좌표: (바깥으로 떨어진 거리, 옆 거리). 성벽 = 0, 적이 오는 쪽이 +.</summary>
        public static (float along, float side) Project(FrontDef f, Vec2 p)
        {
            var d = p - f.Wall;
            return (Dot(d, f.Out), Dot(d, f.Side));
        }

        /// <summary>전선마다 아군·적 수와 교전 여부.</summary>
        public static List<FrontStatus> Status(BattleSim battle, IReadOnlyList<FrontDef> fronts, Vec2 center)
        {
            var map = fronts.ToDictionary(f => f, f => new FrontStatus { Front = f });
            var allies = new Dictionary<FrontDef, List<BattleUnit>>();
            foreach (var f in fronts) allies[f] = new List<BattleUnit>();
            foreach (var u in battle.Units)
            {
                if (u.Escaped) continue;
                bool resident = u.Key.Side == BattleSide.Resident;
                if (resident && u.Zone == null) continue; // 대피자는 전선에 없다
                var f = FrontOf(fronts, center, u);
                if (f == null) continue;
                var s = map[f];
                if (resident)
                {
                    s.Allies++;
                    if (!u.Down) { s.AlliesUp++; allies[f].Add(u); }
                }
                else
                {
                    s.Enemies++;
                    if (!u.Down) s.EnemiesUp++;
                }
            }
            foreach (var u in battle.Units)
            {
                if (u.Key.Side != BattleSide.Enemy || u.Down) continue;
                var f = FrontOf(fronts, center, u);
                if (f == null) continue;
                var s = map[f];
                if (s.Engaged) continue;
                if (Project(f, u.Position).along <= WallContact) { s.Engaged = true; continue; }
                foreach (var a in allies[f])
                    if (Vec2.Distance(a.Position, u.Position) <= AllyContact) { s.Engaged = true; break; }
            }
            return fronts.Select(f => map[f]).ToList();
        }
    }

    /// <summary>전투 유닛의 동작 키 (view3d.json clips: attack→Hammer, fall→Sleep, run→Run, tremble→Terrified, walk, guard).</summary>
    public static class BattleMotion
    {
        public static string Choose(BattleSim battle, BattleUnit u, bool walking, bool attacking)
        {
            if (u.Down) return "fall";
            if (attacking) return "attack";
            string exec = u.Key.Side == BattleSide.Resident ? battle.ExecOf(u) : null;
            if (walking)
            {
                if (exec == BattleExecKinds.Flee || exec == BattleExecKinds.Charge || exec == BattleExecKinds.Rescue) return "run";
                return "walk";
            }
            if (u.FearStage >= 2) return "tremble";
            return "guard";
        }
    }
}
