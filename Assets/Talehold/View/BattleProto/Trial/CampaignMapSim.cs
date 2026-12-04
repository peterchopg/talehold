using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>부대 지도전 수치 (StreamingAssets/Proto/campaign.json). 거리는 타일, 시간은 초.</summary>
    public sealed class CampaignConfig
    {
        /// <summary>부대 하나의 인원(대장 포함).</summary>
        public int MembersPerSquad { get; set; } = 3;
        /// <summary>지도 이동 속도 = 가장 느린 대원 직업 속도 × 이 값 (타일/초).</summary>
        public float MoveScale { get; set; } = 1.0f;
        public float ContactRadius { get; set; } = 1.3f;
        /// <summary>명령별로 집(맡은 자리)에서 이 거리 안의 적 부대를 찾아 막으러 간다.</summary>
        public float HoldAggro { get; set; } = 6f;
        public float InterceptAggro { get; set; } = 13f;
        public float ReserveAggro { get; set; } = 9f;
        /// <summary>아군이 지키는 자리: 성벽에서 바깥으로 이만큼.</summary>
        public float PostOut { get; set; } = 2.2f;
        public float WallHp { get; set; } = 900f;
        public float GateHpScale { get; set; } = 0.85f;
        public float KeepHp { get; set; } = 1200f;
        /// <summary>적 대원 하나가 성벽·성채를 치는 초당 피해(레벨마다 LevelDps 배 증가).</summary>
        public float SiegeDps { get; set; } = 2.5f;
        public float LevelDps { get; set; } = 0.12f;
        /// <summary>패주한 아군이 성채에서 초당 회복하는 체력 비율과 다시 나가는 기준.</summary>
        public float RecoverPerSecond { get; set; } = 0.03f;
        public float RallyRatio { get; set; } = 0.6f;
        /// <summary>패주한 적이 다시 쳐들어오기까지.</summary>
        public float EnemyRegroup { get; set; } = 12f;
        public int EnemySquadsBase { get; set; } = 3;
        public float EnemySquadsPerLevel { get; set; } = 0.7f;
        public int EnemyMembersMin { get; set; } = 2;
        public int EnemyMembersMax { get; set; } = 3;
        /// <summary>레벨마다 적 부대 최대 인원 + (반올림).</summary>
        public float EnemyMembersPerLevel { get; set; } = 0.3f;
        /// <summary>자기 자리에 적이 없으면 성벽·성채를 치는 적을 도우러 간다(가장 가까운 한 부대).</summary>
        public bool AssistIdle { get; set; } = true;
        public float MainShare { get; set; } = 0.4f;
        public float FirstSpawn { get; set; } = 3f;
        public float SpawnInterval { get; set; } = 14f;
        public float TimeLimit { get; set; } = 420f;
        /// <summary>적이 오는 곳(8방향 + 공중). 비어 있으면 기본값(EnsureDefaults). 무게 0이면 쓰지 않는다.</summary>
        public List<CampaignEntryDef> Entries { get; set; } = new List<CampaignEntryDef>();

        /// <summary>예전 campaign.json에 entries가 없으면 기본 9곳(동서남북·대각선 4·공중)을 채운다.</summary>
        public CampaignConfig EnsureDefaults()
        {
            if (Entries.Count > 0) return this;
            Entries.AddRange(new[]
            {
                E("north", "북쪽", 0, -1, 1f), E("northeast", "북동쪽", 1, -1, 0.8f), E("east", "동쪽", 1, 0, 1f), E("southeast", "남동쪽", 1, 1, 0.8f),
                E("south", "남쪽", 0, 1, 1f), E("southwest", "남서쪽", -1, 1, 0.8f), E("west", "서쪽", -1, 0, 1f), E("northwest", "북서쪽", -1, -1, 0.8f),
                new CampaignEntryDef { Id = "sky", Name = "하늘", Kind = "air", Weight = 0f, Distance = 0f },
            });
            return this;
        }

        static CampaignEntryDef E(string id, string name, float x, float y, float w) => new CampaignEntryDef { Id = id, Name = name, DirX = x, DirY = y, Weight = w };
    }

    /// <summary>
    /// 적이 나타나는 곳 하나. kind ground: 요새 중심에서 (dirX, dirY) 방향, 성벽 밖 distance칸에서 나타나 그 방향의 성벽(대각선이면 모서리)을 친다.
    /// kind air: 하늘에서 성벽 안쪽에 떨어져(강하) 성벽을 건너뛰고 성채로 간다(지금은 무게 0, 나중에 켠다).
    /// </summary>
    public sealed class CampaignEntryDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public float DirX { get; set; }
        public float DirY { get; set; }
        public string Kind { get; set; } = "ground";
        public float Weight { get; set; } = 1f;
        /// <summary>ground: 성벽 밖 몇 칸에서 나타나나. air: 성벽 안쪽 몇 칸 깊이에 떨어지나.</summary>
        public float Distance { get; set; } = 9f;
    }

    /// <summary>지도 부대의 대원 하나. 교전이 끝나면 체력이 남는다(쓰러지면 Out, 이번 웨이브 동안 빠진다).</summary>
    public sealed class MapMember
    {
        public string Name;
        public TrialClassDef Class;
        public int Level;
        public string Variant;
        public List<string> Traits = new List<string>();
        public float StatHp = 1f, StatAtk = 1f;
        public int ResidentId;
        public HashSet<int> Friends = new HashSet<int>();
        public TrialMember Source;
        public float HpRatio = 1f;
        public bool Out;
        public int Kills;
    }

    /// <summary>지도 위 부대 하나 (아군은 주요 인물이 이끈다).</summary>
    public sealed class MapSquad
    {
        public int Id, Side, Sector;
        public string Name;
        /// <summary>아군: hold(사수) · intercept(요격) · reserve(예비대). 적: assault.</summary>
        public string Order;
        public readonly List<MapMember> Members = new List<MapMember>();
        public float X, Z, PrevX, PrevZ, HomeX, HomeZ;
        public float Speed;
        public MapEngagement Engagement;
        /// <summary>도우러 가는 적 부대(자기 자리가 조용할 때).</summary>
        public MapSquad Assist;
        public bool Destroyed, Routed, Arrived;
        public float RegroupAt;
        public float SpawnAt;
        public int Waypoint;
        /// <summary>적: 나타난 곳, 거쳐 갈 점들, 성벽을 칠 자리. Air면 성벽을 건너뛴다.</summary>
        public CampaignEntryDef Entry;
        public bool Air;
        public float SpawnX, SpawnZ, AttackX, AttackZ;
        public readonly List<(float x, float z)> Route = new List<(float, float)>();
        public int Wins, Losses;
        /// <summary>지금 하는 일(표시용): 대기 · 행군 · 요격 · 교전 · 공성 · 후퇴 · 전멸.</summary>
        public string Doing = "대기";
        public MapMember Leader => Members[0];
        public bool Alive => !Destroyed && Members.Any(m => !m.Out);
        public bool OnMap => Arrived && Alive;
        public bool Free => OnMap && Engagement == null && !Routed;
        public int Up => Members.Count(m => !m.Out);
        public float HpRatio => Members.Count == 0 ? 0f : Members.Sum(m => m.Out ? 0f : m.HpRatio) / Members.Count;
    }

    /// <summary>부대 둘이 붙은 교전 하나. 안에서는 시험의 장 규칙(TrialSim)으로 싸운다.</summary>
    public sealed class MapEngagement
    {
        public int Id;
        public MapSquad Ally, Enemy;
        public TrialSim Sim;
        public float X, Z, StartTime, EndTime;
        public int Sector;
        public string Where;
        public bool Over;
        public int Winner = -1;
        public readonly Dictionary<int, MapMember> ByUnit = new Dictionary<int, MapMember>();
        public float AllyShare
        {
            get
            {
                float a = Sim.Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).Sum(u => u.Hp);
                float e = Sim.Units.Where(u => u.Side == 1 && u.Alive && !u.Summoned).Sum(u => u.Hp);
                return a / Math.Max(1f, a + e);
            }
        }
    }

    /// <summary>방면 하나: 성벽(성문)·지키는 자리·적 진입로.</summary>
    public sealed class MapSector
    {
        public int Index;
        public FrontDef Front;
        public string Name;
        public bool IsGate;
        public float WallX, WallZ, OutX, OutZ, PostX, PostZ;
        public float WallHp, WallMax;
        public bool Breached;
    }

    /// <summary>
    /// 유니콘 오버로드식 부대 지도전 (프로토 전용 샌드박스, 순수 C#).
    /// 요새 지도 위에서 부대가 움직이고, 아군·적 부대가 붙으면 교전(MapEngagement)이 열려 시험의 장 규칙으로 동시에 자동 진행된다.
    /// 교전이 끝나면 남은 체력이 부대에 돌아가고, 진 쪽은 전멸하거나 패주한다. 성채가 무너지면 패배, 적 부대가 다 사라지면 승리.
    /// </summary>
    public sealed class CampaignMapSim
    {
        public readonly TrialConfig Cfg;
        public readonly CampaignConfig CCfg;
        public readonly List<MapSector> Sectors = new List<MapSector>();
        public readonly List<MapSquad> Squads = new List<MapSquad>();
        public readonly List<MapEngagement> Engagements = new List<MapEngagement>();
        public readonly List<string> Log = new List<string>();
        public float KeepX, KeepZ, KeepHp, KeepMax;
        /// <summary>성벽 범위의 반너비(중심에서 성벽까지, 타일).</summary>
        public float HalfX = 28f, HalfZ = 28f;
        public float Time { get; private set; }
        public int Level { get; }
        public bool Over { get; private set; }
        public int Winner { get; private set; } = -1;
        public string EndReason { get; private set; }
        public string Weather { get; }
        public int MainSector { get; private set; }
        readonly Pcg32 _rng;
        /// <summary>판 시작의 운명 판정(카드 + 주사위). 정해지면 교전마다 시작할 때 효과가 걸린다.</summary>
        public OmenDraw Omen { get; private set; }
        readonly ulong _seed;
        int _nextEngagement;

        public IEnumerable<MapEngagement> Active => Engagements.Where(e => !e.Over);
        public int PendingEnemies => Squads.Count(q => q.Side == 1 && !q.Arrived && !q.Destroyed);
        public int EnemiesLeft => Squads.Count(q => q.Side == 1 && q.Alive);

        public CampaignMapSim(TrialConfig cfg, CampaignConfig ccfg, MapDef map, ulong seed, int level, string mainApproach = null)
        {
            Cfg = cfg;
            CCfg = ccfg ?? new CampaignConfig();
            Level = Math.Max(1, level);
            _seed = seed;
            _rng = new Pcg32(seed, 911);
            var keep = BattleFronts.KeepCenter(map);
            KeepX = keep.X;
            KeepZ = keep.Y;
            KeepHp = KeepMax = CCfg.KeepHp;
            var fronts = BattleFronts.Build(map);
            for (int i = 0; i < fronts.Count; i++)
            {
                var f = fronts[i];
                var zone = map.Zones.Find(z => z.Id == f.Zone);
                bool gate = zone != null && zone.Kind == ZoneKinds.Gate;
                string dir = f.Approach == "north" ? "북" : f.Approach == "south" ? "남" : f.Approach == "west" ? "서" : f.Approach == "east" ? "동" : f.Approach;
                var s = new MapSector
                {
                    Index = i, Front = f, IsGate = gate, Name = dir + (gate ? "쪽 성문" : "벽"),
                    WallX = f.Wall.X, WallZ = f.Wall.Y, OutX = f.Out.X, OutZ = f.Out.Y,
                    PostX = f.Wall.X + f.Out.X * CCfg.PostOut, PostZ = f.Wall.Y + f.Out.Y * CCfg.PostOut,
                };
                s.WallHp = s.WallMax = CCfg.WallHp * (gate ? CCfg.GateHpScale : 1f);
                Sectors.Add(s);
            }
            if (Sectors.Count == 0) throw new InvalidOperationException("지도에 접근로·성벽이 없다");
            var wallTiles = map.Zones.Where(z => z.Kind == ZoneKinds.Wall || z.Kind == ZoneKinds.Gate).SelectMany(z => z.Slots).ToList();
            if (wallTiles.Count > 0)
            {
                HalfX = Math.Max(Math.Abs(wallTiles.Max(t => t[0]) - KeepX), Math.Abs(wallTiles.Min(t => t[0]) - KeepX));
                HalfZ = Math.Max(Math.Abs(wallTiles.Max(t => t[1]) - KeepZ), Math.Abs(wallTiles.Min(t => t[1]) - KeepZ));
            }
            CCfg.EnsureDefaults();
            MainSector = mainApproach != null ? Math.Max(0, Sectors.FindIndex(s => s.Front.Approach == mainApproach)) : (int)(_rng.NextUInt() % (uint)Sectors.Count);
            var w = cfg.Weathers.Count > 0 ? cfg.Weathers[(int)(_rng.NextUInt() % (uint)cfg.Weathers.Count)] : null;
            Weather = w?.Id ?? "clear";
        }

        static float Dist(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
        public string Stamp => $"{(int)Time / 60}:{(int)Time % 60:00}";
        void AddLog(string text) { Log.Add($"{Stamp} {text}"); if (Log.Count > 300) Log.RemoveRange(0, Log.Count - 300); }

        // ───────────────────────── 편성 ─────────────────────────

        /// <summary>주민 명단에서 부대를 만든다: 레벨 높은 사람이 대장, 대장마다 대원 MembersPerSquad−1명. 방면은 주 공격 방향부터 돌아가며.</summary>
        public void AddAllies(IEnumerable<TrialMember> roster)
        {
            var list = roster.OrderByDescending(m => m.Level).ThenBy(m => m.Key).ToList();
            int size = Math.Max(1, CCfg.MembersPerSquad);
            int count = Math.Max(1, (list.Count + size - 1) / size);
            var leaders = list.Take(count).ToList();
            var rest = list.Skip(count).ToList();
            var groups = leaders.Select(l => new List<TrialMember> { l }).ToList();
            for (int i = 0; i < rest.Count; i++) groups[i % count].Add(rest[i]); // 대장 순서대로 한 명씩
            for (int g = 0; g < groups.Count; g++)
            {
                int sector = (MainSector + g) % Sectors.Count;
                var q = AddSquad(0, groups[g][0].Name + " 부대", sector, g < Sectors.Count ? "hold" : "reserve");
                foreach (var m in groups[g])
                    q.Members.Add(new MapMember
                    {
                        Name = m.Name, Class = Cfg.Class(m.ClassId), Level = m.Level, Variant = m.Variant, Traits = m.Traits.ToList(),
                        StatHp = m.StatHp, StatAtk = m.StatAtk, ResidentId = m.ResidentId, Friends = new HashSet<int>(m.Friends), Source = m,
                    });
                PlaceAtHome(q);
                q.Arrived = true;
            }
        }

        public MapSquad AddSquad(int side, string name, int sector, string order)
        {
            var q = new MapSquad { Id = Squads.Count, Side = side, Name = name, Sector = sector, Order = order };
            Squads.Add(q);
            return q;
        }

        public void SetSector(MapSquad q, int sector)
        {
            if (q.Side != 0 || Time > 0f) return;
            q.Sector = ((sector % Sectors.Count) + Sectors.Count) % Sectors.Count;
            PlaceAtHome(q);
        }

        public void SetOrder(MapSquad q, string order)
        {
            if (q.Side != 0) return;
            q.Order = order;
            if (Time <= 0f) PlaceAtHome(q);
        }

        void PlaceAtHome(MapSquad q)
        {
            var s = Sectors[q.Sector];
            if (q.Order == "reserve")
            {
                q.HomeX = KeepX + (s.WallX - KeepX) * 0.35f;
                q.HomeZ = KeepZ + (s.WallZ - KeepZ) * 0.35f;
            }
            else
            {
                int same = Squads.Count(o => o != q && o.Side == 0 && o.Sector == q.Sector && o.Order != "reserve" && o.Id < q.Id);
                float side = (same % 2 == 0 ? 1f : -1f) * ((same + 1) / 2) * 1.6f;
                q.HomeX = s.PostX - s.OutZ * side;
                q.HomeZ = s.PostZ + s.OutX * side;
            }
            if (Time <= 0f) { q.X = q.PrevX = q.HomeX; q.Z = q.PrevZ = q.HomeZ; }
            q.Speed = SpeedOf(q);
        }

        float SpeedOf(MapSquad q)
        {
            var up = q.Members.Where(m => !m.Out && m.Class != null).ToList();
            return up.Count == 0 ? 1f : Math.Max(0.4f, up.Min(m => m.Class.Speed) * CCfg.MoveScale);
        }

        /// <summary>적 부대 일정: 레벨에 맞는 수를 방면에 나누고(주 공격 방향에 MainShare), 시차를 두고 진입로 끝에서 나타난다.</summary>
        public void PlanEnemies()
        {
            int total = CCfg.EnemySquadsBase + (int)Math.Round(CCfg.EnemySquadsPerLevel * (Level - 1));
            var fronts = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row == "front").ToList();
            var others = Cfg.Enemies.Where(e => Cfg.Class(e.Class)?.Row != "front").ToList();
            if (fronts.Count == 0) fronts = Cfg.Enemies;
            if (others.Count == 0) others = Cfg.Enemies;
            var entries = CCfg.Entries.Where(e => e.Weight > 0f).ToList();
            if (entries.Count == 0) entries = CCfg.Entries.Take(1).ToList();
            var mainEntry = entries.FirstOrDefault(e => e.Kind == "ground" && e.Id == Sectors[MainSector].Front.Approach) ?? entries[0];
            var perEntry = new Dictionary<string, int>();
            for (int i = 0; i < total; i++)
            {
                var entry = _rng.Chance(CCfg.MainShare) ? mainEntry : PickEntry(entries);
                perEntry.TryGetValue(entry.Id, out int order);
                perEntry[entry.Id] = order + 1;
                int s = SectorFor(entry);
                var head = fronts[_rng.NextInt(fronts.Count)];
                var q = AddSquad(1, head.Name + " 부대", s, "assault");
                q.SpawnAt = CCfg.FirstSpawn + order * CCfg.SpawnInterval + (float)_rng.NextDouble() * 2.5f;
                int max = CCfg.EnemyMembersMax + (int)Math.Round(CCfg.EnemyMembersPerLevel * (Level - 1));
                int n = CCfg.EnemyMembersMin + _rng.NextInt(Math.Max(1, max - CCfg.EnemyMembersMin + 1));
                var picks = new List<TrialEnemyDef> { head };
                for (int k = 1; k < n; k++) picks.Add(k == 1 ? fronts[_rng.NextInt(fronts.Count)] : others[_rng.NextInt(others.Count)]);
                foreach (var e in picks)
                {
                    var def = Cfg.Class(e.Class);
                    string variant = def.Id == "ranged" ? (_rng.Chance(0.5) ? "archer" : "mage") : def.Id == "lancer" ? (_rng.Chance(0.3) ? "dragon" : "lance") : null;
                    var traits = new List<string>();
                    if (_rng.Chance(0.12)) traits.Add("berserk");
                    if (_rng.Chance(0.08)) traits.Add("coward");
                    q.Members.Add(new MapMember { Name = e.Name, Class = def, Level = Level, Variant = variant, Traits = traits });
                }
                PlaceEnemy(q, entry);
                q.Speed = SpeedOf(q);
                q.Doing = "대기";
            }
            AddLog($"적 {total}개 부대 접근 — 주 공격 {mainEntry.Name}");
            if (Cfg.OmenCards.Count > 0)
            {
                var allies = Squads.Where(q => q.Side == 0).SelectMany(q => q.Members).ToList();
                Omen = new OmenDraw(Cfg, _seed * 131UL + 7UL, allies.FirstOrDefault(m => m.Traits.Contains("lucky"))?.Name, allies.Any(m => m.Traits.Contains("gambler")));
            }
        }

        /// <summary>운명 판정이 끝났음을 기록한다(화면이 카드·주사위를 마친 뒤, 또는 첫 진행에서 자동).</summary>
        public void SealOmen()
        {
            if (Omen == null || _omenSealed) return;
            _omenSealed = true;
            Omen.AutoResolve();
            AddLog($"운명 — {Omen.Card?.Name} · 주사위 {Omen.Total} {Omen.Band?.Name}");
        }
        bool _omenSealed;

        // ───────────────────────── 진행 ─────────────────────────

        public void Step()
        {
            if (Over) return;
            SealOmen();
            float dt = Cfg.StepSeconds;
            Time += dt;
            foreach (var q in Squads) { q.PrevX = q.X; q.PrevZ = q.Z; }

            foreach (var q in Squads.Where(q => q.Side == 1 && !q.Arrived && Time >= q.SpawnAt))
            {
                q.Arrived = true;
                q.Doing = "행군";
                AddLog(q.Air ? $"하늘에서 {q.Name}({q.Members.Count}명)가 성 안으로 떨어졌다!" : $"{q.Entry?.Name ?? Sectors[q.Sector].Name}에서 {q.Name}({q.Members.Count}명) 출현");
            }

            if (CCfg.AssistIdle) AssignAssists();
            foreach (var q in Squads.OrderBy(q => q.Id))
            {
                if (!q.OnMap || q.Engagement != null) continue;
                if (q.Side == 0) MoveAlly(q, dt); else MoveEnemy(q, dt);
            }
            Contacts();

            foreach (var e in Engagements.Where(e => !e.Over).ToList())
            {
                e.Sim.Step();
                if (e.Sim.Over) Finish(e);
            }
            CheckEnd();
        }

        void MoveAlly(MapSquad q, float dt)
        {
            if (q.Routed)
            {
                q.Doing = "후퇴";
                if (MoveTo(q, KeepX, KeepZ, dt, 1.5f))
                {
                    foreach (var m in q.Members.Where(m => !m.Out)) m.HpRatio = Math.Min(1f, m.HpRatio + CCfg.RecoverPerSecond * dt);
                    if (q.Members.Where(m => !m.Out).Select(m => m.HpRatio).DefaultIfEmpty(0f).Average() >= CCfg.RallyRatio) { q.Routed = false; AddLog($"{q.Name} 재정비를 마치고 다시 나간다"); }
                }
                return;
            }
            float aggro = q.Order == "intercept" ? CCfg.InterceptAggro : q.Order == "reserve" ? CCfg.ReserveAggro : CCfg.HoldAggro;
            MapSquad target = null;
            float best = float.MaxValue;
            foreach (var e in Squads)
            {
                if (e.Side != 1 || !e.Free) continue;
                float fromHome = Dist(e.X, e.Z, q.HomeX, q.HomeZ);
                bool threat = fromHome <= aggro || (q.Order == "reserve" && (Sectors[e.Sector].Breached || Dist(e.X, e.Z, KeepX, KeepZ) <= aggro));
                if (!threat) continue;
                float d = Dist(e.X, e.Z, q.X, q.Z);
                if (d < best) { best = d; target = e; }
            }
            if (target == null && q.Assist != null && q.Assist.Free) target = q.Assist;
            if (target != null)
            {
                q.Doing = target == q.Assist ? "지원" : "요격";
                MoveTo(q, target.X, target.Z, dt, 0f);
            }
            else
            {
                q.Doing = MoveTo(q, q.HomeX, q.HomeZ, dt, 0.2f) ? (q.Order == "reserve" ? "예비 대기" : "사수") : "이동";
            }
        }

        /// <summary>성벽·성채를 치는데 아무도 막지 않는 적마다, 할 일 없는 가장 가까운 아군 부대 하나를 보낸다.</summary>
        void AssignAssists()
        {
            foreach (var q in Squads) if (q.Assist != null && (!q.Assist.Free || !q.Free)) q.Assist = null;
            var threats = Squads.Where(e => e.Side == 1 && e.Free && (e.Doing.EndsWith("공격") || e.Doing == "성 안으로")).OrderBy(e => e.Id).ToList();
            foreach (var e in threats)
            {
                if (Squads.Any(a => a.Side == 0 && a.Free && (a.Assist == e || (a.Doing == "요격" && Dist(a.X, a.Z, e.X, e.Z) < CCfg.InterceptAggro)))) continue;
                MapSquad pick = null;
                float best = float.MaxValue;
                foreach (var a in Squads)
                {
                    if (a.Side != 0 || !a.Free || a.Assist != null || a.Doing == "요격") continue;
                    // 자기 방면에 아직 올 적이 있으면 자리를 지킨다
                    if (a.Order == "hold" && Squads.Any(o => o.Side == 1 && o.Alive && o.Sector == a.Sector && !o.Routed)) continue;
                    float d = Dist(a.X, a.Z, e.X, e.Z);
                    if (d < best) { best = d; pick = a; }
                }
                if (pick != null) { pick.Assist = e; AddLog($"{pick.Name}가 {Sectors[e.Sector].Name}을 도우러 간다"); }
            }
        }

        void MoveEnemy(MapSquad q, float dt)
        {
            var s = Sectors[q.Sector];
            if (q.Routed)
            {
                q.Doing = "패주";
                MoveTo(q, q.SpawnX, q.SpawnZ, dt, 0.5f);
                if (Time >= q.RegroupAt) { q.Routed = false; q.Waypoint = 0; AddLog($"{q.Name}가 전열을 가다듬고 다시 온다"); }
                return;
            }
            // 가까운 아군이 있으면 그쪽으로 (부딪히기)
            MapSquad near = null;
            float nd = 2.8f;
            foreach (var a in Squads)
            {
                if (a.Side != 0 || !a.Free) continue;
                float d = Dist(a.X, a.Z, q.X, q.Z);
                if (d < nd) { nd = d; near = a; }
            }
            if (near != null) { q.Doing = "돌격"; MoveTo(q, near.X, near.Z, dt, 0f); return; }

            if (q.Waypoint < q.Route.Count)
            {
                var p = q.Route[q.Waypoint];
                q.Doing = "행군";
                if (MoveTo(q, p.x, p.z, dt, 0.4f)) q.Waypoint++;
                return;
            }
            float siege = q.Members.Count(m => !m.Out) * CCfg.SiegeDps * (1f + CCfg.LevelDps * (Level - 1));
            if (!q.Air && !s.Breached)
            {
                if (MoveTo(q, q.AttackX, q.AttackZ, dt, 0.3f))
                {
                    q.Doing = s.IsGate && q.Entry?.Id == s.Front.Approach ? "성문 공격" : "성벽 공격";
                    s.WallHp -= siege * dt;
                    if (s.WallHp <= 0f)
                    {
                        s.WallHp = 0f;
                        s.Breached = true;
                        AddLog($"▼ {s.Name}이 무너졌다! 적이 성 안으로");
                    }
                }
                else q.Doing = "행군";
                return;
            }
            if (MoveTo(q, KeepX, KeepZ, dt, 2.2f))
            {
                q.Doing = "성채 공격";
                KeepHp = Math.Max(0f, KeepHp - siege * dt);
            }
            else q.Doing = "성 안으로";
        }

        CampaignEntryDef PickEntry(List<CampaignEntryDef> entries)
        {
            float total = entries.Sum(e => e.Weight);
            float r = (float)_rng.NextDouble() * total;
            foreach (var e in entries) { r -= e.Weight; if (r < 0f) return e; }
            return entries[entries.Count - 1];
        }

        static (float x, float z) Dir(CampaignEntryDef e)
        {
            float l = (float)Math.Sqrt(e.DirX * e.DirX + e.DirY * e.DirY);
            return l < 1e-4f ? (0f, -1f) : (e.DirX / l, e.DirY / l);
        }

        /// <summary>중심에서 그 방향으로 성벽(사각형)에 닿는 거리.</summary>
        float ToWall(float dx, float dz) => Math.Min(Math.Abs(dx) < 1e-4f ? float.MaxValue : HalfX / Math.Abs(dx), Math.Abs(dz) < 1e-4f ? float.MaxValue : HalfZ / Math.Abs(dz));

        /// <summary>그 방향과 가장 가까운 방면(성벽): 대각선이면 모서리를 끼는 두 방면 중 ID가 빠른 쪽.</summary>
        int SectorFor(CampaignEntryDef e)
        {
            var (dx, dz) = Dir(e);
            int best = 0;
            float bestDot = float.MinValue;
            foreach (var s in Sectors)
            {
                float ol = Math.Max(1e-4f, (float)Math.Sqrt(s.OutX * s.OutX + s.OutZ * s.OutZ));
                float dot = (dx * s.OutX + dz * s.OutZ) / ol;
                if (dot > bestDot + 1e-4f) { bestDot = dot; best = s.Index; }
            }
            return best;
        }

        /// <summary>나타날 자리·거칠 점·성벽을 칠 자리. 땅: 성벽 밖 distance칸 → 성벽 앞 2.5칸 → 성벽 바로 앞. 공중: 성벽 안쪽에 떨어져 곧장 성채로.</summary>
        void PlaceEnemy(MapSquad q, CampaignEntryDef e)
        {
            q.Entry = e;
            q.Air = e.Kind == "air";
            q.Route.Clear();
            if (q.Air)
            {
                var g = CCfg.Entries.Where(x => x.Kind != "air").ToList();
                (float x, float z) d = g.Count > 0 ? Dir(g[_rng.NextInt(g.Count)]) : (0f, -1f);
                float t = ToWall(d.x, d.z) - Math.Max(2f, e.Distance);
                q.SpawnX = KeepX + d.x * t;
                q.SpawnZ = KeepZ + d.z * t;
                q.Sector = NearestSector(q.SpawnX, q.SpawnZ);
            }
            else
            {
                var (dx, dz) = Dir(e);
                float t = ToWall(dx, dz);
                q.SpawnX = KeepX + dx * (t + e.Distance);
                q.SpawnZ = KeepZ + dz * (t + e.Distance);
                q.Route.Add((KeepX + dx * (t + 2.5f), KeepZ + dz * (t + 2.5f)));
                q.AttackX = KeepX + dx * (t + 0.9f);
                q.AttackZ = KeepZ + dz * (t + 0.9f);
            }
            q.X = q.PrevX = q.SpawnX;
            q.Z = q.PrevZ = q.SpawnZ;
        }

        /// <summary>목표 쪽으로 한 걸음. 도착(within 안)이면 참.</summary>
        static bool MoveTo(MapSquad q, float x, float z, float dt, float within)
        {
            float dx = x - q.X, dz = z - q.Z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d <= within + 1e-3f) return true;
            float step = Math.Min(d - within, q.Speed * dt);
            q.X += dx / d * step;
            q.Z += dz / d * step;
            return d - step <= within + 1e-3f;
        }

        void Contacts()
        {
            foreach (var a in Squads.Where(a => a.Side == 0).OrderBy(a => a.Id).ToList())
            {
                if (!a.Free) continue;
                MapSquad hit = null;
                float best = CCfg.ContactRadius;
                foreach (var e in Squads)
                {
                    if (e.Side != 1 || !e.Free) continue;
                    float d = Dist(a.X, a.Z, e.X, e.Z);
                    if (d <= best) { best = d; hit = e; }
                }
                if (hit != null) StartEngagement(a, hit);
            }
        }

        public int NearestSector(float x, float z)
        {
            int best = 0;
            float bd = float.MaxValue;
            foreach (var s in Sectors)
            {
                float d = Dist(x, z, s.WallX, s.WallZ);
                if (d < bd) { bd = d; best = s.Index; }
            }
            return best;
        }

        MapEngagement StartEngagement(MapSquad ally, MapSquad enemy)
        {
            var e = new MapEngagement { Id = _nextEngagement++, Ally = ally, Enemy = enemy, StartTime = Time };
            e.X = (ally.X + enemy.X) * 0.5f;
            e.Z = (ally.Z + enemy.Z) * 0.5f;
            e.Sector = NearestSector(e.X, e.Z);
            var s = Sectors[e.Sector];
            float fromWall = Dist(e.X, e.Z, s.WallX, s.WallZ);
            e.Where = fromWall < 2.5f ? $"{s.Name} 앞" : Dist(e.X, e.Z, KeepX, KeepZ) < 5f ? "성채 앞" : $"{s.Name} 바깥 {Math.Round(fromWall)}칸";
            // 서로 마주 보게 조금 떼어 세운다
            float dx = enemy.X - ally.X, dz = enemy.Z - ally.Z, l = Math.Max(0.01f, (float)Math.Sqrt(dx * dx + dz * dz));
            ally.X = e.X - dx / l * 0.55f; ally.Z = e.Z - dz / l * 0.55f;
            enemy.X = e.X + dx / l * 0.55f; enemy.Z = e.Z + dz / l * 0.55f;

            var sim = new TrialSim(Cfg, _seed * 31UL + (ulong)e.Id * 7919UL + 17UL, Level, 1, Array.Empty<string>()) { FixedWeather = Weather, NoSpawnEvents = true, NoOmen = true };
            var aq = sim.AddSquad(0);
            foreach (var m in ally.Members.Where(m => !m.Out && m.Class != null))
            {
                var u = sim.AddUnit(aq, m.Class, m.Name, m.Level, m.Variant, m.Traits, m.StatHp, m.StatAtk, m.ResidentId);
                u.Friends.UnionWith(m.Friends);
                u.Hp = Math.Max(1f, u.MaxHp * m.HpRatio);
                e.ByUnit[u.Id] = m;
            }
            var eq = sim.AddSquad(1);
            foreach (var m in enemy.Members.Where(m => !m.Out && m.Class != null))
            {
                var u = sim.AddUnit(eq, m.Class, m.Name, m.Level, m.Variant, m.Traits);
                u.Hp = Math.Max(1f, u.MaxHp * m.HpRatio);
                e.ByUnit[u.Id] = m;
            }
            sim.Begin();
            if (Omen != null)
            {
                SealOmen();
                sim.Commit();
                sim.ApplyEffects(Omen.Effects, "운명");
            }
            e.Sim = sim;
            ally.Engagement = enemy.Engagement = e;
            ally.Doing = enemy.Doing = "교전";
            Engagements.Add(e);
            AddLog($"⚔ 교전 시작 — {ally.Name} vs {enemy.Name} ({e.Where})");
            return e;
        }

        void Finish(MapEngagement e)
        {
            e.Over = true;
            e.EndTime = Time;
            e.Winner = e.Sim.Winner;
            foreach (var u in e.Sim.Units)
            {
                if (!e.ByUnit.TryGetValue(u.Id, out var m)) continue;
                m.Kills += u.Kills;
                if (u.Alive) m.HpRatio = Math.Max(0.05f, u.Hp / Math.Max(1f, u.MaxHp));
                else if (u.Fled) m.HpRatio = Math.Max(0.05f, u.Hp / Math.Max(1f, u.MaxHp)); // 달아났다가 부대로 돌아온다
                else { m.Out = true; m.HpRatio = 0f; }
            }
            var win = e.Winner == 0 ? e.Ally : e.Enemy;
            var lose = e.Winner == 0 ? e.Enemy : e.Ally;
            win.Wins++;
            lose.Losses++;
            e.Ally.Engagement = e.Enemy.Engagement = null;
            win.Speed = SpeedOf(win);
            lose.Speed = SpeedOf(lose);
            if (!lose.Alive)
            {
                lose.Destroyed = true;
                lose.Doing = "전멸";
                AddLog($"{win.Name} 승리 — {lose.Name} 전멸 ({e.Sim.EndReason})");
            }
            else
            {
                lose.Routed = true;
                lose.RegroupAt = Time + CCfg.EnemyRegroup;
                lose.Doing = lose.Side == 0 ? "후퇴" : "패주";
                AddLog($"{win.Name} 승리 — {lose.Name} {(lose.Side == 0 ? "성채로 후퇴" : "패주")} ({e.Sim.EndReason})");
            }
            if (!win.Alive) { win.Destroyed = true; win.Doing = "전멸"; }
        }

        void CheckEnd()
        {
            if (KeepHp <= 0f) { End(1, "성채 함락"); return; }
            if (!Squads.Any(q => q.Side == 0 && q.Alive) && Active.Count() == 0) { End(1, "아군 부대 전멸"); return; }
            if (!Squads.Any(q => q.Side == 1 && q.Alive) && Active.Count() == 0) { End(0, "적 부대 전멸"); return; }
            if (Time >= CCfg.TimeLimit && Active.Count() == 0) End(KeepHp >= KeepMax * 0.5f ? 0 : 1, "시간 종료 · 성채 상태로 판정");
        }

        void End(int winner, string reason)
        {
            Over = true;
            Winner = winner;
            EndReason = reason;
            AddLog(winner == 0 ? $"방어 성공! ({reason})" : $"방어 실패… ({reason})");
        }
    }
}
