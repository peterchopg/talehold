using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>방법 B 설정. StreamingAssets/Proto/siege.json에서 읽고, 없으면 기본값. 직업·특성·날씨·재앙·대사는 trial.json을 같이 쓴다.</summary>
    public sealed class SiegeConfig
    {
        public float WallHpBase { get; set; } = 700f;
        public float WallHpPerLevel { get; set; } = 250f;
        public int WallUpgradeCost { get; set; } = 180;
        public int MaxWallLevel { get; set; } = 5;
        public float KeepHp { get; set; } = 1200f;
        /// <summary>적이 구조물(바리케이드·성벽·성채)에 주는 피해 배율.</summary>
        public float StructureDamage { get; set; } = 0.4f;
        /// <summary>방법 B 적 체력·공격 배율 (성벽 방어 보정).</summary>
        public float EnemyHp { get; set; } = 0.5f;
        public float EnemyAtk { get; set; } = 0.85f;
        public int KeepRepairCost { get; set; } = 80;
        public float KeepRepairAmount { get; set; } = 400f;
        /// <summary>성벽 위 아군이 받는 피해 배율(엄폐).</summary>
        public float WallCover { get; set; } = 0.7f;
        /// <summary>성벽 위 원거리 유닛 사거리 보너스(m).</summary>
        public float WallRangeBonus { get; set; } = 1.5f;
        /// <summary>성벽 위 높이(m, 화면용).</summary>
        public float WallHeight { get; set; } = 1.4f;

        /// <summary>성채 수비대: 성채 둘레 KeepShotRange 안의 적에게 주기마다 화살.</summary>
        public float KeepShotDamage { get; set; } = 12f;
        public float KeepShotInterval { get; set; } = 1.4f;
        public float KeepShotRange { get; set; } = 7f;
        /// <summary>성벽이 뚫리면 그 방면 아군이 물러나는 성채 앞 거리(m).</summary>
        public float FallbackDistance { get; set; } = 4f;
        public int TowerCost { get; set; } = 120;
        public float TowerDamage { get; set; } = 16f;
        public float TowerInterval { get; set; } = 1.8f;
        public float TowerRange { get; set; } = 9f;
        public int BarricadeCost { get; set; } = 70;
        public float BarricadeHp { get; set; } = 350f;
        public int TrapCost { get; set; } = 60;
        public int TrapCount { get; set; } = 3;
        public float TrapDamage { get; set; } = 28f;

        public int BaseEnemies { get; set; } = 5;
        public int EnemiesPerWave { get; set; } = 2;
        /// <summary>주 공격 방향으로 가는 몫.</summary>
        public float MainShare { get; set; } = 0.4f;
        public float SpawnInterval { get; set; } = 2.5f;
        public int GroupMin { get; set; } = 1;
        public int GroupMax { get; set; } = 3;
        public int SurgeMin { get; set; } = 2;
        public int SurgeMax { get; set; } = 3;
        public float FrenzyAtk { get; set; } = 0.4f;
        public float FrenzySeconds { get; set; } = 10f;
        public float CollapseWallDamage { get; set; } = 0.35f;
        public float CollapseFallChance { get; set; } = 0.5f;

        public float HoldDistance { get; set; } = 2.2f;
        public float FrontLeash { get; set; } = 4.5f;
        public float AirLeash { get; set; } = 9f;
        public float AmbushDistance { get; set; } = 7f;
        public float AmbushLeash { get; set; } = 6f;
        public float RepairPerSecond { get; set; } = 4f;
        public float TimeLimit { get; set; } = 240f;

        public int WaveGoldBase { get; set; } = 120;
        public int WaveGoldPerWave { get; set; } = 30;
        public int GoldPerKill { get; set; } = 4;
        public int LoseGold { get; set; } = 50;
    }

    /// <summary>방면 하나: 접근로 → 성벽·성문 구역 → 성채.</summary>
    public sealed class SiegeSector
    {
        public int Index;
        public FrontDef Front;
        public string Name;
        public bool IsGate;
        public readonly List<(float x, float z)> WallSlots = new List<(float, float)>();
        public float WallX, WallZ, OutX, OutZ, SideX, SideZ, SpawnX, SpawnZ;
        public float WallHp, WallMax;
        /// <summary>성벽 슬롯이 퍼진 반폭(m). 적이 이 너비 안에서 성벽에 붙는다.</summary>
        public float HalfSpan;
        public bool Breached;
        public bool Tower;
        public float TowerTimer;
        public bool Barricade;
        public float BarricadeHp;
        public float LastDown = -9f;
        /// <summary>이번 웨이브에 이 방면으로 오는 적 수(예고).</summary>
        public int Planned;
        public int Spawned;

        public (float, float) At(float along, float side) => (WallX + OutX * along + SideX * side, WallZ + OutZ * along + SideZ * side);
    }

    /// <summary>
    /// 방법 B "4방향 쿼터뷰 웨이브 방어" 샌드박스. Talehold 요새 맵의 접근로·구역에서 4방면을 만들고,
    /// 방면마다 성벽(성문) 체력, 성벽 위·전열·공중·매복 자리, 망루·바리케이드·함정을 둔다.
    /// 적은 방면별로 몰려와 바리케이드 → 성벽 → (뚫리면) 성채를 노린다. 공통 규칙은 TrialCombat.
    /// 좌표는 맵 타일(1칸 = 1m): X = 타일 x, Z = 타일 y.
    /// </summary>
    public sealed class SiegeSim : TrialCombat
    {
        public readonly SiegeConfig S;
        public readonly List<SiegeSector> Sectors = new List<SiegeSector>();
        public float KeepX, KeepZ, KeepHp, KeepMax;
        public int Wave { get; }
        public int MainSector { get; private set; } = -1;
        public int Kills { get; private set; }
        float _keepTimer;
        readonly List<(float time, int sector, TrialEnemyDef def)> _pending = new List<(float, int, TrialEnemyDef)>();
        public int PendingCount => _pending.Count;
        public int TotalPlanned { get; private set; }

        public SiegeSim(TrialConfig cfg, SiegeConfig s, MapDef map, ulong seed, int wave, int wallLevel, float keepHp,
            IList<bool> towers, IList<bool> barricades, IList<bool> traps)
            : base(cfg, seed, wave, 1, null)
        {
            S = s;
            Wave = Math.Max(1, wave);
            var center = BattleFronts.KeepCenter(map);
            KeepX = center.X;
            KeepZ = center.Y;
            KeepMax = s.KeepHp;
            KeepHp = Math.Min(KeepMax, keepHp <= 0f ? KeepMax : keepHp);
            var fronts = BattleFronts.Build(map);
            foreach (var f in fronts)
            {
                var zone = map.Zones.Find(z => z.Id == f.Zone);
                var sec = new SiegeSector
                {
                    Index = Sectors.Count, Front = f, IsGate = zone?.Kind == ZoneKinds.Gate,
                    WallX = f.Wall.X, WallZ = f.Wall.Y, OutX = f.Out.X, OutZ = f.Out.Y, SideX = f.Side.X, SideZ = f.Side.Y,
                };
                if (zone != null) foreach (var p in zone.Slots) sec.WallSlots.Add((p[0], p[1]));
                if (sec.WallSlots.Count == 0) sec.WallSlots.Add((sec.WallX, sec.WallZ));
                sec.HalfSpan = Math.Max(1f, sec.WallSlots.Max(p => Math.Abs((p.x - sec.WallX) * sec.SideX + (p.z - sec.WallZ) * sec.SideZ)));
                var pts = map.Approaches.TryGetValue(f.Approach, out var list) ? list : null;
                var far = pts?.OrderByDescending(p => (p[0] - KeepX) * (p[0] - KeepX) + (p[1] - KeepZ) * (p[1] - KeepZ)).FirstOrDefault();
                (sec.SpawnX, sec.SpawnZ) = far != null ? ((float)far[0], (float)far[1]) : sec.At(12f, 0f);
                sec.WallMax = s.WallHpBase + s.WallHpPerLevel * (Math.Max(1, wallLevel) - 1);
                if (sec.IsGate) sec.WallMax *= 0.85f; // 성문은 성벽보다 약하다
                sec.WallHp = sec.WallMax;
                int i = sec.Index;
                sec.Tower = towers != null && i < towers.Count && towers[i];
                sec.Barricade = barricades != null && i < barricades.Count && barricades[i];
                sec.BarricadeHp = sec.Barricade ? s.BarricadeHp : 0f;
                if (traps != null && i < traps.Count && traps[i])
                    for (int k = 0; k < s.TrapCount; k++)
                    {
                        var (tx, tz) = sec.At(3.5f, (k - (s.TrapCount - 1) * 0.5f) * 2f);
                        Traps.Add(new TrialTrap { X = tx, Z = tz, OwnerSide = 0, Damage = s.TrapDamage, Root = 2f });
                    }
                Sectors.Add(sec);
            }
            foreach (var sec in Sectors) sec.Name = SectorName(sec);
        }

        static string SectorName(SiegeSector s)
        {
            string dir = s.Front.Approach switch { "north" => "북", "south" => "남", "west" => "서", "east" => "동", _ => s.Front.Approach };
            return dir + (s.IsGate ? "쪽 성문" : "벽");
        }

        // ───────────────────────── 준비 ─────────────────────────

        /// <summary>아군을 방면·자리에 세운다. post: wall · front · air · ambush.</summary>
        public TrialUnit AddDefender(int sector, string post, TrialClassDef def, string name, int level, string variant, IEnumerable<string> traits,
            float statHp, float statAtk, int residentId, int indexInPost)
        {
            var sec = Sectors[Math.Max(0, Math.Min(Sectors.Count - 1, sector))];
            var u = CreateUnit(0, sec.Index, def, name, level, variant, traits, statHp, statAtk, residentId, null);
            u.Sector = sec.Index;
            u.Post = post;
            (float x, float z) home;
            switch (post)
            {
                case "wall": home = sec.WallSlots[indexInPost % sec.WallSlots.Count]; if (indexInPost >= sec.WallSlots.Count) home = (home.x - sec.OutX * 0.8f, home.z - sec.OutZ * 0.8f); break;
                case "air": home = sec.At(S.HoldDistance + 1.5f, (indexInPost - 0.5f) * 2f); break;
                case "ambush": home = sec.At(S.AmbushDistance, (indexInPost % 2 == 0 ? -1f : 1f) * (3f + indexInPost)); break;
                default: home = sec.At(S.HoldDistance, (indexInPost - 1f) * 1.3f); break;
            }
            u.HomeX = u.X = u.PrevX = home.x;
            u.HomeZ = u.Z = u.PrevZ = home.z;
            u.Y = post == "wall" ? S.WallHeight : post == "air" ? 2.5f : 0f;
            if (post == "wall" && def.Range > 2.5f) u.Range += S.WallRangeBonus;
            return u;
        }

        /// <summary>웨이브 구성: 총수 = 기본 + 웨이브당, 주 공격 방면에 MainShare, 나머지는 고르게. 2~3명씩 묶어 차례로 나온다.</summary>
        public void PlanWave()
        {
            int total = S.BaseEnemies + S.EnemiesPerWave * (Wave - 1);
            MainSector = _rng.NextInt(Sectors.Count);
            var fronts = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row == "front").ToList();
            var others = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row != "front").ToList();
            var bySector = new List<TrialEnemyDef>[Sectors.Count];
            for (int i = 0; i < Sectors.Count; i++) bySector[i] = new List<TrialEnemyDef>();
            for (int n = 0; n < total; n++)
            {
                int sec = _rng.Chance(S.MainShare) ? MainSector : _rng.NextInt(Sectors.Count);
                var def = _rng.Chance(0.6) ? fronts[_rng.NextInt(fronts.Count)] : others[_rng.NextInt(others.Count)];
                bySector[sec].Add(def);
            }
            float t = 3f;
            bool any = true;
            int round = 0;
            while (any)
            {
                any = false;
                for (int i = 0; i < Sectors.Count; i++)
                {
                    int group = _rng.Range(S.GroupMin, S.GroupMax + 1);
                    for (int g = 0; g < group && bySector[i].Count > 0; g++)
                    {
                        _pending.Add((t + i * 0.4f, i, bySector[i][0]));
                        bySector[i].RemoveAt(0);
                        any = true;
                    }
                }
                t += S.SpawnInterval;
                if (++round > 200) break;
            }
            foreach (var p in _pending) Sectors[p.sector].Planned++;
            TotalPlanned = _pending.Count;
            var j = Card($"웨이브 {Wave} 침공 예고", "event");
            foreach (var s in Sectors) j.Lines.Add((s.Name, s.Planned + "명" + (s.Index == MainSector ? " (주 공격)" : "")));
            j.Result = $"총 {TotalPlanned}명";
        }

        public void Begin()
        {
            var w = StartWeather();
            AddLog($"웨이브 {Wave} 시작 · 날씨 {w.Name} · 주 공격 {Sectors[MainSector].Name}");
            foreach (var u in Units.Where(u => u.Side == 0).OrderBy(_ => _flavor.NextUInt()).Take(3)) Say(u, "start");
            foreach (var u in Units.Where(u => u.Side == 0))
                u.Morale += Cfg.MoralePerFriend * Units.Count(o => o.Side == 0 && o.Sector == u.Sector && o != u && u.Friends.Contains(o.ResidentId));
        }

        // ───────────────────────── 진행 ─────────────────────────

        public void Step()
        {
            if (Over) return;
            float dt = Cfg.StepSeconds;
            BeginStep(dt);
            SpawnDue();
            Towers(dt);
            foreach (var u in Units.ToList())
                if (u.Alive) { if (u.Side == 0) Defend(u, dt); else Assault(u, dt); }
            EndStep();
            CheckEnd();
        }

        void SpawnDue()
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                var p = _pending[i];
                if (p.time > Time) continue;
                SpawnEnemy(p.sector, p.def, 0);
                _pending.RemoveAt(i--);
            }
        }

        TrialUnit SpawnEnemy(int sector, TrialEnemyDef e, int offset)
        {
            var sec = Sectors[sector];
            var def = Cfg.Class(e.Class);
            string variant = def.Id == "ranged" ? (_rng.Chance(0.5) ? "archer" : "mage") : def.Id == "lancer" ? (_rng.Chance(0.3) ? "dragon" : "lance") : null;
            var traits = new List<string>();
            if (_rng.Chance(0.12)) traits.Add("berserk");
            if (_rng.Chance(0.08)) traits.Add("coward");
            if (_rng.Chance(0.08)) traits.Add("rod");
            var u = CreateUnit(1, sector, def, e.Name, Wave, variant, traits, S.EnemyHp, S.EnemyAtk, 0, null);
            u.Sector = sector;
            u.HomeX = ((float)_rng.NextDouble() * 2f - 1f) * sec.HalfSpan; // 성벽 어디에 붙을지(옆 거리)
            u.HomeZ = Time; // 적은 나온 시각을 둔다(은신 시간)
            float side = (sec.Spawned % 3 - 1) * 1.2f + offset * 0.6f;
            u.X = u.PrevX = sec.SpawnX + sec.SideX * side;
            u.Z = u.PrevZ = sec.SpawnZ + sec.SideZ * side;
            u.Y = def.Row == "air" ? 2.5f : 0f;
            u.AttackTimer = (float)_rng.NextDouble() * u.Cooldown;
            u.AbilityTimer = def.AbilityCooldown * 0.6f;
            sec.Spawned++;
            return u;
        }

        void Towers(float dt)
        {
            _keepTimer += dt;
            if (_keepTimer >= S.KeepShotInterval)
            {
                var k = Units.Where(e => e.Side == 1 && e.Alive && D2(e.X, e.Z, KeepX, KeepZ) <= S.KeepShotRange * S.KeepShotRange).OrderBy(e => D2(e.X, e.Z, KeepX, KeepZ)).ThenBy(e => e.Id).FirstOrDefault();
                if (k != null)
                {
                    _keepTimer = 0f;
                    Fx.Add(new TrialFx { Kind = "arrow", X = KeepX, Z = KeepZ, X2 = k.X, Z2 = k.Z, Time = Time });
                    Damage(null, k, S.KeepShotDamage, "성채 수비대");
                }
            }
            foreach (var s in Sectors)
            {
                // 성벽 위 공병은 성벽을 고친다
                if (!s.Breached && s.WallHp < s.WallMax && Units.Any(u => u.Side == 0 && u.Alive && u.Sector == s.Index && u.Post == "wall" && u.Class.Ability == "bomb"))
                    s.WallHp = Math.Min(s.WallMax, s.WallHp + S.RepairPerSecond * dt);
                if (!s.Tower) continue;
                s.TowerTimer += dt;
                if (s.TowerTimer < S.TowerInterval) continue;
                var (tx, tz) = s.At(-0.5f, 0f);
                var t = Units.Where(e => e.Side == 1 && e.Alive && D2(e.X, e.Z, tx, tz) <= S.TowerRange * S.TowerRange).OrderBy(e => D2(e.X, e.Z, tx, tz)).ThenBy(e => e.Id).FirstOrDefault();
                if (t == null) continue;
                s.TowerTimer = 0f;
                Fx.Add(new TrialFx { Kind = "arrow", X = tx, Z = tz, X2 = t.X, Z2 = t.Z, Time = Time });
                Damage(null, t, S.TowerDamage, "망루");
            }
        }

        static float D2(float ax, float az, float bx, float bz) => (ax - bx) * (ax - bx) + (az - bz) * (az - bz);

        // ───────────────────────── 아군 ─────────────────────────

        void Defend(TrialUnit u, float dt)
        {
            if (Time < u.StunUntil) return;
            var sec = Sectors[u.Sector];
            if (u.Fleeing)
            {
                MoveToward(u, KeepX, KeepZ, EffSpeed(u) * 1.2f, dt);
                u.Y = 0f;
                if (D2(u.X, u.Z, KeepX, KeepZ) < 1.5f) { u.Fled = true; u.Fleeing = false; AddLog($"{u.Name}이(가) 성채로 숨어 버렸다."); }
                return;
            }
            if (u.Stealth && Time > 12f && u.Post != "ambush") u.Stealth = false;
            Ability(u, dt);
            if (u.Post == "wall" && sec.Breached && u.Y > 0f) u.Y = 0f; // 뚫리면 성벽에서 내려온다

            TrialUnit t;
            if (Time < u.ConfuseUntil)
                t = Units.Where(e => e != u && e.Alive && !e.Stealth).OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).FirstOrDefault();
            else
            {
                u.RetargetTimer -= dt;
                t = u.Target;
                if (t == null || !t.Alive || t.Stealth || u.RetargetTimer <= 0f)
                {
                    t = PickForDefender(u);
                    u.Target = t;
                    u.RetargetTimer = 0.8f;
                }
            }
            bool wall = u.Post == "wall" && !sec.Breached;
            if (t == null)
            {
                if (D2(u.X, u.Z, u.HomeX, u.HomeZ) > 0.04f) MoveToward(u, u.HomeX, u.HomeZ, EffSpeed(u), dt);
                return;
            }
            float leash = Leash(u) + EffRange(u) + 3.5f;
            if (!wall && D2(t.X, t.Z, u.HomeX, u.HomeZ) > leash * leash)
            {
                MoveToward(u, u.HomeX, u.HomeZ, EffSpeed(u), dt);
                return;
            }
            Fight(u, t, dt, !wall);
        }

        float Leash(TrialUnit u) => u.Post switch { "air" => S.AirLeash, "ambush" => S.AmbushLeash, "wall" => 3f, _ => S.FrontLeash };

        TrialUnit PickForDefender(TrialUnit u)
        {
            var sec = Sectors[u.Sector];
            bool wall = u.Post == "wall" && !sec.Breached;
            float reach = wall ? EffRange(u) : Leash(u) + EffRange(u) + 3f;
            float cx = wall ? u.X : u.HomeX, cz = wall ? u.Z : u.HomeZ;
            var foes = Units.Where(e => e.Side == 1 && e.Alive && !e.Stealth && D2(e.X, e.Z, cx, cz) <= reach * reach).ToList();
            var attacker = u.LastHitBy;
            if (attacker != null && attacker.Alive && !attacker.Stealth && attacker.Side == 1 && !foes.Contains(attacker)
                && (wall ? Dist(u, attacker) <= EffRange(u) : D2(attacker.X, attacker.Z, cx, cz) <= (reach + 3f) * (reach + 3f)))
                return attacker; // 나를 친 적에게 반격
            if (foes.Count == 0 && sec.Breached) // 뚫린 방면이면 성채 쪽으로 들어온 적을 막는다
                foes = Units.Where(e => e.Side == 1 && e.Alive && !e.Stealth && D2(e.X, e.Z, KeepX, KeepZ) <= 64f).ToList();
            if (foes.Count == 0) return null;
            bool melee = u.Class.Range < 2.5f;
            if (melee)
            {
                var tank = foes.Where(e => e.Class.Ability == "taunt" && Dist(u, e) <= e.Class.AbilityPower).OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).FirstOrDefault();
                if (tank != null && u.Class.Targeting == "nearest") return tank;
            }
            switch (u.Class.Targeting)
            {
                case "backline":
                    var back = foes.Where(e => e.Class.Row != "front").OrderBy(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();
                    if (back != null) return back;
                    break;
                case "weakest": return foes.OrderBy(e => e.Hp).ThenBy(e => e.Id).First();
                case "cluster": return foes.OrderByDescending(e => foes.Count(o => Dist(o, e) <= 1.5f)).ThenBy(e => Dist(u, e)).ThenBy(e => e.Id).First();
            }
            return foes.OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).First();
        }

        // ───────────────────────── 적 ─────────────────────────

        void Assault(TrialUnit u, float dt)
        {
            if (Time < u.StunUntil) return;
            var sec = Sectors[u.Sector];
            if (u.Fleeing)
            {
                MoveToward(u, sec.SpawnX + sec.OutX * 3f, sec.SpawnZ + sec.OutZ * 3f, EffSpeed(u) * 1.2f, dt);
                if (D2(u.X, u.Z, KeepX, KeepZ) > D2(sec.SpawnX, sec.SpawnZ, KeepX, KeepZ) + 4f) { u.Fled = true; u.Fleeing = false; }
                return;
            }
            Ability(u, dt);
            if (u.Stealth && Time - u.HomeZ > 6f) u.Stealth = false; // 적 은신은 나온 지 6초까지
            bool air = u.Class.Row == "air";
            bool ranged = u.Class.Range >= 2.5f;

            // 1) 맞붙을 아군
            TrialUnit t = null;
            if (Time < u.ConfuseUntil) t = Units.Where(e => e != u && e.Alive && !e.Stealth).OrderBy(e => Dist(u, e)).ThenBy(e => e.Id).FirstOrDefault();
            else
            {
                float reach = air ? 10f : ranged ? EffRange(u) + 2f : 3f;
                t = Units.Where(a => a.Side == 0 && a.Alive && !a.Stealth && Targetable(u, a) && Dist(u, a) <= reach)
                    .OrderBy(a => a.Class.Ability == "taunt" && !ranged && Dist(u, a) <= a.Class.AbilityPower ? 0 : 1).ThenBy(a => Dist(u, a)).ThenBy(a => a.Id).FirstOrDefault();
            }
            if (t != null) { u.Target = t; u.SiegeTarget = null; Fight(u, t, dt); return; }
            if (air) { MoveToward(u, sec.WallX, sec.WallZ, EffSpeed(u), dt); return; }

            // 2) 구조물: 바리케이드 → 성벽(성문) → 성채
            float bx, bz, reachS;
            string target;
            if (sec.Barricade && sec.BarricadeHp > 0f) { (bx, bz) = sec.At(2.5f, 0f); target = "barricade"; reachS = 1.4f; }
            else if (!sec.Breached) { (bx, bz) = sec.At(1.0f, u.HomeX); target = "wall"; reachS = 1.4f; }
            else { bx = KeepX; bz = KeepZ; target = "keep"; reachS = 3.2f; }
            if (ranged && target != "keep") reachS = Math.Max(reachS, EffRange(u) * 0.8f);
            if (D2(u.X, u.Z, bx, bz) > reachS * reachS)
            {
                if (Time >= u.RootUntil) MoveToward(u, bx, bz, EffSpeed(u), dt);
                return;
            }
            u.SiegeTarget = target;
            u.AttackTimer -= dt * AttackSpeed(u);
            if (u.AttackTimer > 0f) return;
            u.AttackTimer = u.Cooldown;
            u.LastAttackTime = Time;
            float dmg = u.Atk * AtkMultiplier(u) * (u.Class.Heavy ? 1.5f : 1f) * S.StructureDamage;
            if (ranged) Fx.Add(new TrialFx { Kind = "arrow", X = u.X, Z = u.Z, X2 = bx, Z2 = bz, Time = Time });
            Fx.Add(new TrialFx { Kind = "chip", X = bx, Z = bz, Time = Time });
            if (target == "barricade")
            {
                sec.BarricadeHp -= dmg;
                if (sec.BarricadeHp <= 0f) { sec.Barricade = false; sec.BarricadeHp = 0f; AddLog($"{sec.Name} 바리케이드가 부서졌다."); }
            }
            else if (target == "wall")
            {
                sec.WallHp -= dmg;
                if (sec.WallHp <= 0f) Breach(sec, u.Name);
            }
            else
            {
                KeepHp -= dmg;
                if (KeepHp < 0f) KeepHp = 0f;
            }
        }

        /// <summary>근접 적은 성벽이 서 있는 동안 성벽 위 아군을 칠 수 없다(원거리·공중은 된다).</summary>
        bool Targetable(TrialUnit enemy, TrialUnit ally)
        {
            if (ally.Post != "wall" || ally.Y <= 0f) return true;
            return enemy.Class.Range >= 2.5f || enemy.Class.Row == "air";
        }

        void Breach(SiegeSector sec, string by)
        {
            sec.WallHp = 0f;
            sec.Breached = true;
            var j = Card($"{sec.Name} 붕괴!", "event");
            j.Lines.Add(("마지막 일격", by));
            j.Result = "적이 성채로 향한다";
            AddLog($"{sec.Name}이(가) 뚫렸다!");
            Fx.Add(new TrialFx { Kind = "hole", X = sec.WallX, Z = sec.WallZ, Radius = 2.5f, Time = Time });
            int k = 0;
            foreach (var a in Units.Where(a => a.Side == 0 && a.Alive && a.Sector == sec.Index)) // 성채 앞으로 물러나 막는다
            {
                a.HomeX = KeepX + sec.OutX * S.FallbackDistance + sec.SideX * (k % 3 - 1) * 1.3f;
                a.HomeZ = KeepZ + sec.OutZ * S.FallbackDistance + sec.SideZ * (k % 3 - 1) * 1.3f;
                if (a.Post == "wall") a.Post = "front";
                a.Y = a.Class.Row == "air" ? a.Y : 0f;
                k++;
            }
            j.Lines.Add(("후퇴", $"{k}명이 성채 앞으로"));
            var s = Units.Where(a => a.Side == 0 && a.Alive && a.Sector == sec.Index && !a.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (s != null) Say(s, "siege", null, 1f, true);
        }

        // ───────────────────────── 공통 엔진에 주는 것 ─────────────────────────

        protected override bool VectorMoves => true;
        protected override float FrenzyBonus => S.FrenzyAtk;
        protected override bool SameGroup(TrialUnit a, TrialUnit b) => a.Side == b.Side && a.Sector == b.Sector;
        protected override float LastAllyDown(TrialUnit u) => u.Sector >= 0 && u.Side == 0 ? Sectors[u.Sector].LastDown : -9f;
        protected override float TakenMultiplier(TrialUnit u) => u.Post == "wall" && u.Y > 0f ? S.WallCover : 1f;
        protected override bool InCombat(TrialUnit u) => Units.Any(e => e.Side != u.Side && e.Alive && Dist(u, e) <= 12f);

        protected override void OnUnitDown(TrialUnit u)
        {
            if (u.Side == 0 && u.Sector >= 0) Sectors[u.Sector].LastDown = Time;
            if (u.Side == 1 && !u.Summoned) Kills++;
        }

        protected override void SpawnSummon(TrialUnit owner, float x, float z)
        {
            var def = new TrialClassDef { Id = "skeleton", Name = "해골병", Row = "front", Hp = 45, Atk = 7, Def = 2, Range = 1.1f, Speed = 1.6f, Cooldown = 1.1f, Targeting = "nearest", Ability = "", Model = owner.Model };
            var s = CreateUnit(owner.Side, owner.Squad, def, "해골병", owner.Level, null, null, 1f, 1f, 0, owner.Side == 0 ? "oswald" : owner.Model);
            s.Summoned = true;
            s.Sector = owner.Sector;
            s.Post = "front";
            if (owner.Side == 0 && owner.Sector >= 0)
            {
                var sec = Sectors[owner.Sector];
                (x, z) = sec.At(S.HoldDistance + 0.8f, (Units.Count(o => o.Summoned && o.Sector == sec.Index) % 3 - 1) * 1.2f);
            }
            s.X = s.PrevX = s.HomeX = x;
            s.Z = s.PrevZ = s.HomeZ = z;
            Fx.Add(new TrialFx { Kind = "summon", X = x, Z = z, Time = Time });
        }

        protected override void OnSupply()
        {
            foreach (var s in Sectors) if (!s.Breached) s.WallHp = Math.Min(s.WallMax, s.WallHp + s.WallMax * 0.2f);
            KeepHp = Math.Min(KeepMax, KeepHp + KeepMax * 0.1f);
            AddLog("보급: 성벽과 성채를 보수했다.");
        }

        protected override void OnMadness()
        {
            int n = 0;
            foreach (var e in Units.Where(e => e.Side == 1 && e.Alive)) { e.FrenzyUntil = Time + S.FrenzySeconds; n++; }
            if (n == 0) return;
            var j = Card("광폭 웨이브", "event");
            j.Lines.Add(("적 공격", $"+{Pct(S.FrenzyAtk)}% · {S.FrenzySeconds:0}초"));
            j.Result = $"적 {n}명 광폭";
            AddLog("광기가 적들을 집어삼켰다!");
        }

        /// <summary>지반 붕괴: 한 방면 성벽이 크게 깎이고, 그 성벽 위 아군은 떨어질 수 있다.</summary>
        protected override void Sinkhole()
        {
            var cand = Sectors.Where(s => !s.Breached).ToList();
            if (cand.Count == 0) return;
            var sec = cand[_rng.NextInt(cand.Count)];
            float dmg = sec.WallMax * S.CollapseWallDamage;
            sec.WallHp -= dmg;
            Fx.Add(new TrialFx { Kind = "hole", X = sec.WallX, Z = sec.WallZ, Radius = 2f, Time = Time });
            var j = Card($"지반 붕괴 · {sec.Name}", "event");
            j.Lines.Add(("성벽 피해", $"{Math.Round(dmg)} ({Pct(S.CollapseWallDamage)}%)"));
            foreach (var u in Units.Where(u => u.Side == 0 && u.Alive && u.Sector == sec.Index && u.Post == "wall").ToList())
            {
                float p = S.CollapseFallChance * (u.Class.Heavy ? Cfg.HeavyFallMultiplier : 1f);
                int need = Pct(p), roll = D100();
                bool fall = roll <= need;
                if (fall && u.Has("lucky")) { roll = D100(); fall = roll <= need; }
                j.Lines.Add((u.Name + (u.Class.Heavy ? " (무거움)" : ""), $"d100 {roll} / {need} → {(fall ? "추락" : "버팀")}"));
                if (!fall) continue;
                u.StunUntil = Time + 3f;
                Damage(null, u, u.MaxHp * 0.2f, "붕괴");
                Say(u, "fall", null, 0.8f);
            }
            if (sec.WallHp <= 0f) Breach(sec, "지반 붕괴");
            else j.Result = $"{sec.Name} {Math.Round(sec.WallHp)}/{Math.Round(sec.WallMax)}";
        }

        /// <summary>특정 방면 기습: 한 방면에 적이 한꺼번에 몰려든다.</summary>
        protected override void Siege()
        {
            int sector = _rng.NextInt(Sectors.Count);
            int n = _rng.Range(S.SurgeMin, S.SurgeMax + 1);
            var j = Card($"기습! {Sectors[sector].Name}", "event");
            j.Lines.Add(("방면", $"d{Sectors.Count} → {Sectors[sector].Name}"));
            j.Lines.Add(("증원", $"{n}명"));
            for (int i = 0; i < n; i++)
            {
                var e = Cfg.Enemies[_rng.NextInt(Cfg.Enemies.Count)];
                SpawnEnemy(sector, e, i);
            }
            TotalPlanned += n;
            Sectors[sector].Planned += n;
            j.Result = "적 증원!";
            var s = Units.Where(a => a.Side == 0 && a.Alive && a.Sector == sector && !a.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault()
                    ?? Units.Where(a => a.Side == 0 && a.Alive && !a.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (s != null) Say(s, "siege", null, 1f, true);
        }

        void CheckEnd()
        {
            int enemies = Units.Count(u => u.Side == 1 && u.Alive && !u.Summoned);
            bool done = _pending.Count == 0 && enemies == 0;
            if (KeepHp > 0f && !done && Time < S.TimeLimit) return;
            Over = true;
            if (KeepHp <= 0f) { Winner = 1; EndReason = "성채 함락"; }
            else if (done) { Winner = 0; EndReason = "웨이브 격퇴"; }
            else { Winner = 0; EndReason = "버텨 냈다 · 남은 적은 물러났다"; }
            AddLog(Winner == 0 ? $"웨이브 {Wave} 방어 성공! ({EndReason})" : $"성채가 함락됐다… (웨이브 {Wave})");
            foreach (var u in Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).Take(2)) Say(u, Winner == 0 ? "victory" : "defeat", null, 1f, true);
        }
    }
}
