using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>시험의 장 참가자 하나. Talehold 주민이면 ResidentId가 있고, 의용병이면 0.</summary>
    public sealed class TrialMember
    {
        public int Key;
        public int ResidentId;
        public string Name;
        public string ArchetypeId, RaceId;
        public string ClassId;
        public string Variant;
        public int Level = 1;
        public int Xp;
        public float StatHp = 1f, StatAtk = 1f;
        public List<string> Traits = new List<string>();
        public HashSet<int> Friends = new HashSet<int>();
        /// <summary>분대 번호. -1이면 대기.</summary>
        public int Squad = -1;
        public bool Recruit;
        public int Battles;
        /// <summary>이 직업을 고른 근거(육성 반영 설명용).</summary>
        public string Why;
        /// <summary>방법 B: 맡은 방면(-1 대기)과 자리(wall · front · air · ambush).</summary>
        public int Sector = -1;
        public string Post;
    }

    public sealed class TrialReportLine
    {
        public string Name, ClassName, Note;
        public int Kills, Xp, Level;
        public bool LevelUp, Survived;
    }

    public sealed class TrialReport
    {
        public bool Win;
        public string Reason;
        public float Duration;
        public int Gold;
        public int Events;
        public int NextTrialLevel;
        public readonly List<TrialReportLine> Lines = new List<TrialReportLine>();
    }

    /// <summary>
    /// 시험의 장 진행 상태 (세션 동안만). Talehold 주민을 읽어 12직업으로 배정하고, 요새·방어시설·분대를 세팅하고,
    /// 전투 뒤 경험치·레벨·특성 변화·보상을 정산한다. 순수 C#. Talehold Sim 상태는 바꾸지 않는다.
    /// </summary>
    public sealed class TrialState
    {
        static readonly string[] StatIds = { "str", "agi", "int", "wil", "cha", "dex" };
        static readonly string[] SkillIds = { "melee", "ranged", "magic", "healing", "command", "craft", "farming", "cooking" };

        public readonly TrialConfig Cfg;
        public readonly List<TrialMember> Members = new List<TrialMember>();
        public int Gold;
        public int FortressLevel = 1;
        public int TrialLevel = 1;
        public readonly HashSet<string> Defenses = new HashSet<string>();
        public int Battles;
        public ulong Seed;
        int _nextKey = 1;
        readonly Dictionary<int, TrialMember> _byUnit = new Dictionary<int, TrialMember>();

        public TrialState(TrialConfig cfg, ulong seed)
        {
            Cfg = cfg;
            Seed = seed;
            Gold = cfg.StartGold;
        }

        public int MaxSquads => Cfg.SquadsByLevel.Count == 0 ? 2 : Cfg.SquadsByLevel[Math.Min(Cfg.SquadsByLevel.Count - 1, Math.Max(0, FortressLevel - 1))];
        public int DefenseSlots => FortressLevel;
        public int FortressCost => Cfg.FortressUpgradeCost * FortressLevel;

        /// <summary>Talehold 주민 → 참가자. 직업은 능력치·기술·직무·특성 점수로, 같은 직업이 몰리지 않게 고른다.</summary>
        public static TrialState FromWorld(World world, TrialConfig cfg)
        {
            var state = new TrialState(cfg, world.Rng.Seed);
            var taken = new Dictionary<string, int>();
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                var m = new TrialMember
                {
                    Key = state._nextKey++, ResidentId = c.Id.Value, Name = c.Name, ArchetypeId = c.ArchetypeId, RaceId = c.RaceId,
                };
                TrialClassDef best = null;
                float bestScore = float.MinValue;
                string bestWhy = null;
                foreach (var def in cfg.Classes)
                {
                    var (score, why) = Score(c, def);
                    score -= 3f * (taken.TryGetValue(def.Id, out var n) ? n : 0);
                    if (score > bestScore) { bestScore = score; best = def; bestWhy = why; }
                }
                m.ClassId = best.Id;
                m.Why = bestWhy;
                taken[best.Id] = (taken.TryGetValue(best.Id, out var k) ? k : 0) + 1;
                m.Variant = VariantOf(c, best.Id);
                int skill = 0;
                foreach (var kv in best.Affinity) if (Array.IndexOf(SkillIds, kv.Key) >= 0) skill = Math.Max(skill, c.Skill(kv.Key)?.Level ?? 0);
                m.Level = Math.Max(1, Math.Min(5, 1 + skill / 2));
                m.StatHp = 1f + (c.Stats[StatId.Str] + c.Stats[StatId.Wil] - 20) * 0.015f;
                m.StatAtk = 1f + (Primary(c, best.Id, m.Variant) - 10) * 0.03f;
                foreach (var t in c.Traits)
                    if (cfg.TraitMap.TryGetValue(t, out var mapped) && !m.Traits.Contains(mapped)) m.Traits.Add(mapped);
                foreach (var kv in cfg.ExtraTraitChance.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    var r = new Pcg32(world.Rng.Seed ^ (ulong)(c.Id.Value * 7919), (ulong)kv.Key.GetHashCodeStable());
                    if (r.Chance(kv.Value) && !m.Traits.Contains(kv.Key)) m.Traits.Add(kv.Key);
                }
                foreach (var o in world.Characters.All)
                {
                    if (o == c) continue;
                    var label = world.Relations.Get(c.Id, o.Id)?.Label;
                    if (label == "friend" || label == "best_friend") m.Friends.Add(o.Id.Value);
                }
                state.Members.Add(m);
            }
            state.AutoAssign();
            return state;
        }

        static (float, string) Score(Character c, TrialClassDef def)
        {
            float s = 0f;
            var why = new List<(float, string)>();
            foreach (var kv in def.Affinity)
            {
                float v = 0f;
                string label = null;
                int stat = Array.IndexOf(StatIds, kv.Key);
                if (stat >= 0) { v = c.Stats[(StatId)stat] * 0.1f * kv.Value; label = kv.Key.ToUpperInvariant() + " " + c.Stats[(StatId)stat]; }
                else if (Array.IndexOf(SkillIds, kv.Key) >= 0) { int lv = c.Skill(kv.Key)?.Level ?? 0; v = lv * kv.Value; if (lv > 0) label = SkillName(kv.Key) + " " + lv; }
                else if (kv.Key.StartsWith("job:", StringComparison.Ordinal)) { if (c.JobId == kv.Key.Substring(4)) { v = kv.Value; label = "직무"; } }
                else if (kv.Key.StartsWith("trait:", StringComparison.Ordinal)) { if (c.Traits.Contains(kv.Key.Substring(6))) { v = kv.Value; label = "특성"; } }
                s += v;
                if (label != null && v > 0f) why.Add((v, label));
            }
            return (s, string.Join(", ", why.OrderByDescending(w => w.Item1).Take(2).Select(w => w.Item2)));
        }

        static string SkillName(string id) => id switch
        {
            "melee" => "근접전", "ranged" => "사격", "magic" => "마법", "healing" => "치유", "command" => "지휘",
            "craft" => "제작", "farming" => "농업", "cooking" => "요리", _ => id,
        };

        static string VariantOf(Character c, string classId)
        {
            if (classId == "ranged") return (c.Skill("magic")?.Level ?? 0) > (c.Skill("ranged")?.Level ?? 0) ? "mage" : "archer";
            if (classId == "lancer") return (c.Skill("magic")?.Level ?? 0) >= 3 || (c.Skill("command")?.Level ?? 0) >= 4 ? "dragon" : "lance";
            return null;
        }

        static int Primary(Character c, string classId, string variant) => classId switch
        {
            "tank" or "warrior" or "paladin" or "lancer" => c.Stats[StatId.Str],
            "ranged" => variant == "mage" ? c.Stats[StatId.Int] : c.Stats[StatId.Agi],
            "healer" or "druid" => c.Stats[StatId.Wil],
            "summoner" => c.Stats[StatId.Int],
            "bard" => c.Stats[StatId.Cha],
            "engineer" => c.Stats[StatId.Dex],
            _ => c.Stats[StatId.Agi],
        };

        // ───────────────────────── 세팅 ─────────────────────────

        /// <summary>대기 중인 참가자를 분대에 채운다: 전열부터 분대마다 고르게.</summary>
        public void AutoAssign()
        {
            foreach (var m in Members) m.Squad = -1;
            int squads = MaxSquads;
            var counts = new int[squads];
            var order = Members.OrderBy(m => RowOrder(m)).ThenBy(m => m.Key).ToList();
            int i = 0;
            foreach (var m in order)
            {
                for (int t = 0; t < squads; t++)
                {
                    int q = (i + t) % squads;
                    if (counts[q] >= Cfg.SquadSize) continue;
                    m.Squad = q;
                    counts[q]++;
                    break;
                }
                i++;
            }
        }

        int RowOrder(TrialMember m) => Cfg.Class(m.ClassId)?.Row switch { "front" => 0, "air" => 2, _ => 1 };

        /// <summary>다음 분대로 옮긴다 (대기 → 1 → 2 … → 대기). 꽉 찬 분대는 건너뛴다.</summary>
        public void CycleSquad(TrialMember m)
        {
            int n = MaxSquads;
            for (int step = 1; step <= n + 1; step++)
            {
                int next = (m.Squad + 1 + step - 1) % (n + 1);
                int target = next == n ? -1 : next;
                if (target == -1 || Members.Count(o => o.Squad == target && o != m) < Cfg.SquadSize) { m.Squad = target; return; }
            }
        }

        /// <summary>직업을 다음 것으로 바꾼다 (시험용).</summary>
        public void CycleClass(TrialMember m)
        {
            int i = Cfg.Classes.FindIndex(c => c.Id == m.ClassId);
            var next = Cfg.Classes[(i + 1) % Cfg.Classes.Count];
            m.ClassId = next.Id;
            m.Variant = next.Id == "ranged" ? "archer" : next.Id == "lancer" ? "lance" : null;
            m.Why = "직접 바꿈";
        }

        public bool UpgradeFortress()
        {
            if (FortressLevel >= Cfg.MaxFortressLevel || Gold < FortressCost) return false;
            Gold -= FortressCost;
            FortressLevel++;
            return true;
        }

        public bool ToggleDefense(string id)
        {
            var def = Cfg.Defenses.Find(d => d.Id == id);
            if (def == null) return false;
            if (Defenses.Remove(id)) { Gold += def.Cost; return true; }
            if (Defenses.Count >= DefenseSlots || Gold < def.Cost) return false;
            Gold -= def.Cost;
            Defenses.Add(id);
            return true;
        }

        public TrialMember Recruit(string classId)
        {
            var def = Cfg.Class(classId);
            if (def == null || Gold < Cfg.RecruitCost) return null;
            Gold -= Cfg.RecruitCost;
            var m = new TrialMember
            {
                Key = _nextKey++, Name = "의용 " + def.Name, ClassId = def.Id, Recruit = true, Level = Math.Max(1, TrialLevel - 1),
                Variant = def.Id == "ranged" ? "archer" : def.Id == "lancer" ? "lance" : null, Why = "의용병",
            };
            Members.Add(m);
            CycleSquad(m);
            return m;
        }

        // ───────────────────────── 전투·정산 ─────────────────────────

        public TrialSim CreateBattle()
        {
            Battles++;
            var sim = new TrialSim(Cfg, Seed + (ulong)Battles * 1000003UL, TrialLevel, FortressLevel, Defenses);
            _byUnit.Clear();
            for (int q = 0; q < MaxSquads; q++)
            {
                var members = Members.Where(m => m.Squad == q).ToList();
                if (members.Count == 0) continue;
                var squad = sim.AddSquad(0);
                foreach (var m in members)
                {
                    var u = sim.AddUnit(squad, Cfg.Class(m.ClassId), m.Name, m.Level, m.Variant, m.Traits, m.StatHp, m.StatAtk, m.ResidentId);
                    u.Friends.UnionWith(m.Friends);
                    _byUnit[u.Id] = m;
                }
            }
            sim.GenerateEnemies();
            sim.Begin();
            return sim;
        }

        public TrialMember MemberOf(TrialUnit u) => u != null && _byUnit.TryGetValue(u.Id, out var m) ? m : null;

        /// <summary>전투 하나의 성장: 경험치·레벨·특성 변화 (A·B 공통).</summary>
        TrialReportLine Grow(TrialUnit u, TrialMember m, bool win, Pcg32 rng)
        {
            m.Battles++;
            bool survived = u.Alive;
            int xp = u.Kills * Cfg.XpKill + (survived ? Cfg.XpSurvive : 0) + (win ? Cfg.XpWin : 0);
            m.Xp += xp;
            bool up = false;
            while (m.Xp >= Cfg.XpPerLevel * m.Level) { m.Xp -= Cfg.XpPerLevel * m.Level; m.Level++; up = true; }
            var notes = new List<string>();
            if (u.Fled) notes.Add("전장 이탈");
            else if (u.Down) notes.Add("쓰러짐");
            if (u.Raging) notes.Add("광폭화했다");
            if (u.WasCharged) notes.Add("번개를 흡수했다");
            if (m.Traits.Contains("coward") && u.HadFleeCheck && !u.FledOnce && survived && rng.Chance(Cfg.OvercomeChance))
            {
                m.Traits.Remove("coward");
                if (!m.Traits.Contains("brave")) m.Traits.Add("brave");
                notes.Add("두려움을 이겨냈다 → 겁쟁이 → 용맹");
            }
            if (u.WasStruck && survived && !m.Traits.Contains("rod") && rng.Chance(Cfg.GainRodChance))
            {
                m.Traits.Add("rod");
                notes.Add("벼락을 맞고 살아남았다 → 피뢰침 체질");
            }
            if (u.FledOnce && !m.Traits.Contains("coward") && !m.Traits.Contains("brave") && rng.Chance(Cfg.GainCowardChance))
            {
                m.Traits.Add("coward");
                notes.Add("도망친 기억 → 겁쟁이");
            }
            return new TrialReportLine
            {
                Name = m.Name, ClassName = u.ClassName, Kills = u.Kills, Xp = xp, Level = m.Level, LevelUp = up, Survived = survived,
                Note = string.Join(" · ", notes),
            };
        }

        public TrialReport Settle(TrialSim sim)
        {
            var r = new TrialReport { Win = sim.Winner == 0, Reason = sim.EndReason, Duration = sim.Time, Events = sim.EventsFired };
            var rng = new Pcg32(Seed + (ulong)Battles * 7777UL, 99u);
            foreach (var u in sim.Units.Where(u => u.Side == 0 && !u.Summoned))
            {
                var m = MemberOf(u);
                if (m == null) continue;
                r.Lines.Add(Grow(u, m, r.Win, rng));
            }
            r.Gold = r.Win ? Cfg.WinGold + Cfg.WinGoldPerLevel * TrialLevel : Cfg.LoseGold;
            Gold += r.Gold;
            if (r.Win) TrialLevel++;
            r.NextTrialLevel = TrialLevel;
            return r;
        }

        // ───────────────────────── 방법 B: 4방향 방어 ─────────────────────────

        public SiegeConfig SCfg = new SiegeConfig();
        public int Wave = 1;
        public int WallLevel = 1;
        /// <summary>성채 체력(웨이브 사이에 이어진다). 0 이하면 가득 찬 것으로 본다.</summary>
        public float KeepHp;
        public readonly bool[] Towers = new bool[4];
        public readonly bool[] Barricades = new bool[4];
        public readonly bool[] TrapsOwned = new bool[4];
        public int SiegeBattles;
        public int WallCost => SCfg.WallUpgradeCost * WallLevel;

        /// <summary>직업 → 기본 자리: 전열 직업은 성문·성벽 앞, 후열은 성벽 위, 비행은 공중, 암살자는 매복.</summary>
        public string DefaultPost(TrialMember m)
        {
            var c = Cfg.Class(m.ClassId);
            if (c == null) return "wall";
            if (c.Ability == "ambush") return "ambush";
            if (c.Row == "air") return "air";
            return c.Row == "front" ? "front" : "wall";
        }

        /// <summary>방면 4곳에 고르게: 전열부터 돌아가며.</summary>
        public void AutoAssignSiege(int sectors = 4)
        {
            int i = 0;
            foreach (var m in Members.OrderBy(m => RowOrder(m)).ThenBy(m => m.Key))
            {
                m.Sector = i++ % sectors;
                m.Post = DefaultPost(m);
            }
        }

        public void CycleSector(TrialMember m, int sectors = 4)
        {
            m.Sector = m.Sector + 1 >= sectors ? -1 : m.Sector + 1;
            if (m.Post == null) m.Post = DefaultPost(m);
        }

        /// <summary>자리를 돌린다: 성벽 위 → 전열 → 공중 → 매복.</summary>
        public void CyclePost(TrialMember m)
        {
            string[] posts = { "wall", "front", "air", "ambush" };
            int k = Array.IndexOf(posts, m.Post ?? DefaultPost(m));
            m.Post = posts[(k + 1) % posts.Length];
        }

        public bool UpgradeWall()
        {
            if (WallLevel >= SCfg.MaxWallLevel || Gold < WallCost) return false;
            Gold -= WallCost;
            WallLevel++;
            return true;
        }

        public bool RepairKeep()
        {
            if (KeepHp <= 0f || KeepHp >= SCfg.KeepHp || Gold < SCfg.KeepRepairCost) return false;
            Gold -= SCfg.KeepRepairCost;
            KeepHp = Math.Min(SCfg.KeepHp, KeepHp + SCfg.KeepRepairAmount);
            return true;
        }

        public bool Buy(bool[] owned, int sector, int cost)
        {
            if (sector < 0 || sector >= owned.Length || owned[sector] || Gold < cost) return false;
            Gold -= cost;
            owned[sector] = true;
            return true;
        }

        public SiegeSim CreateSiege(MapDef map)
        {
            SiegeBattles++;
            var sim = new SiegeSim(Cfg, SCfg, map, Seed + (ulong)SiegeBattles * 2000003UL, Wave, WallLevel, KeepHp, Towers, Barricades, TrapsOwned);
            _byUnit.Clear();
            var used = new Dictionary<(int, string), int>();
            foreach (var m in Members.Where(m => m.Sector >= 0).OrderBy(m => m.Key))
            {
                string post = m.Post ?? DefaultPost(m);
                used.TryGetValue((m.Sector, post), out var idx);
                used[(m.Sector, post)] = idx + 1;
                var u = sim.AddDefender(m.Sector, post, Cfg.Class(m.ClassId), m.Name, m.Level, m.Variant, m.Traits, m.StatHp, m.StatAtk, m.ResidentId, idx);
                u.Friends.UnionWith(m.Friends);
                _byUnit[u.Id] = m;
            }
            sim.PlanWave();
            sim.Begin();
            return sim;
        }

        public TrialReport SettleSiege(SiegeSim sim)
        {
            var r = new TrialReport { Win = sim.Winner == 0, Reason = sim.EndReason, Duration = sim.Time, Events = sim.EventsFired };
            var rng = new Pcg32(Seed + (ulong)SiegeBattles * 8888UL, 98u);
            foreach (var u in sim.Units.Where(u => u.Side == 0 && !u.Summoned))
            {
                var m = MemberOf(u);
                if (m == null) continue;
                r.Lines.Add(Grow(u, m, r.Win, rng));
            }
            r.Gold = r.Win ? SCfg.WaveGoldBase + SCfg.WaveGoldPerWave * Wave + SCfg.GoldPerKill * sim.Kills : SCfg.LoseGold + SCfg.GoldPerKill * sim.Kills;
            Gold += r.Gold;
            for (int i = 0; i < Barricades.Length && i < sim.Sectors.Count; i++) Barricades[i] = sim.Sectors[i].Barricade;
            for (int i = 0; i < TrapsOwned.Length; i++) TrapsOwned[i] = false; // 함정은 한 웨이브용
            if (r.Win) { Wave++; KeepHp = sim.KeepHp; }
            else KeepHp = 0f; // 함락되면 재정비: 같은 웨이브를 성채를 다시 세우고 처음부터
            r.NextTrialLevel = Wave;
            return r;
        }
    }

    static class StableHash
    {
        /// <summary>문자열 → 고정 해시 (string.GetHashCode는 실행마다 바뀔 수 있다).</summary>
        public static uint GetHashCodeStable(this string s)
        {
            uint h = 2166136261u;
            foreach (char ch in s) { h ^= ch; h *= 16777619u; }
            return h;
        }
    }
}
