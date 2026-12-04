using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Sim.Core;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>시험의 장 전투 유닛. 좌표는 m: X는 전장 길이(아군 0 → 적 ArenaLength), Z는 앞뒤 깊이, Y는 공중 높이.</summary>
    public sealed class TrialUnit
    {
        public int Id;
        public string Name;
        public TrialClassDef Class;
        /// <summary>궁수·마법사(archer/mage), 창기병·드래곤 나이트(lance/dragon). 나머지는 null.</summary>
        public string Variant;
        /// <summary>0 아군, 1 적.</summary>
        public int Side;
        public int Squad;
        public int Level = 1;
        /// <summary>Talehold 주민 ID 값. 의용병·적은 0.</summary>
        public int ResidentId;
        public string Model;
        public List<string> Traits = new List<string>();
        public HashSet<int> Friends = new HashSet<int>();

        public float MaxHp, Hp, Atk, Def, Range, Speed, Cooldown;
        public float X, Z, Y, PrevX, PrevZ;
        public float AttackTimer, AbilityTimer, RetargetTimer;
        public int AttackCount;
        public float Morale;
        public bool Down, Fled, Fleeing, Stealth, Raging, Summoned, LowHpSaid, Dashing, DiveReady = true;
        public float StunUntil, RootUntil, ConfuseUntil, ChargedUntil, SlowUntil, LastAttackTime = -9f, LastSpeech = -9f, LastFleeCard = -9f;
        public TrialUnit Target;
        /// <summary>마지막으로 이 유닛을 때린 상대(반격용).</summary>
        public TrialUnit LastHitBy;

        public int Kills;
        public float DamageDealt;
        public bool WasStruck, WasCharged, FledOnce, RagedOnce, HadFleeCheck;

        /// <summary>방법 B: 맡은 구역(-1 없음), 자리(wall · front · air · ambush), 지킬 지점, 공격 중인 구조물(barricade · wall · keep).</summary>
        public int Sector = -1;
        public string Post;
        public float HomeX, HomeZ;
        public string SiegeTarget;
        public float FrenzyUntil;
        // 돌발 사건 효과 (A)
        public float BuffAtk, BuffUntil;
        /// <summary>운명 효과: 받는 피해 ±(TakenMod) 기한.</summary>
        public float TakenMod, TakenUntil;

        public bool Alive => !Down && !Fled;
        public float HpRatio => MaxHp <= 0f ? 0f : Hp / MaxHp;
        public bool Has(string trait) => Traits.Contains(trait);
        public string ClassName => Variant == "archer" ? "궁수" : Variant == "mage" ? "마법사" : Variant == "lance" ? "창기병" : Variant == "dragon" ? "드래곤 나이트" : Class.Name;
    }

    /// <summary>판정 카드: 무엇을, 어떤 가중치·확률로, 몇이 나와서, 어떻게 됐는지.</summary>
    public sealed class TrialJudgment
    {
        public float Time;
        public string Title;
        public string Kind;
        public readonly List<(string label, string value)> Lines = new List<(string, string)>();
        public bool HasRoll;
        public int Roll, Need;
        public bool Ok;
        public string Result;
    }

    public sealed class TrialSpeech
    {
        public TrialUnit Unit;
        public string Text;
        public float Time;
    }

    /// <summary>화면 연출 신호 (View가 읽어 그린다).</summary>
    public sealed class TrialFx
    {
        public string Kind; // bolt · boom · fizzle · heal · arrow · hole · trap · flash · charge · breath · summon · roots · gust
        public float X, Z, X2, Z2, Radius, Time;
    }

    /// <summary>육성한 주민이 능력을 쓴 순간(View가 스킬 컷인을 띄운다).</summary>
    public sealed class TrialSkillCast
    {
        public TrialUnit Unit;
        public string Ability;
        public float Time;
    }

    public sealed class TrialPopup
    {
        public TrialUnit Unit;
        public string Text;
        public string Kind; // dmg · crit · heal · miss · info
        public float Time;
    }

    public sealed class TrialTrap
    {
        public float X, Z;
        public int OwnerSide;
        public float Damage, Root;
    }

    /// <summary>
    /// 전투 프로토타입 공통 엔진(방법 A·B). 순수 C#, 시드 결정론(전투 판정은 Pcg32 하나, 대사 고르기는 따로).
    /// 12직업 능력·피해·특성(겁쟁이·광폭화·과적재 도박…)·날씨·재앙·판정 카드·대사를 맡는다.
    /// 이동·표적·전장 모양은 파생 클래스(TrialSim = A 시험의 장, SiegeSim = B 4방향 방어)가 정한다.
    /// </summary>
    public abstract class TrialCombat
    {
        public readonly TrialConfig Cfg;
        protected readonly Pcg32 _rng;
        protected readonly Pcg32 _flavor;
        public float Time { get; protected set; }
        public string Weather { get; protected set; } = "clear";
        public int TrialLevel { get; }
        public int FortressLevel { get; }
        public readonly HashSet<string> Defenses;
        public readonly List<TrialUnit> Units = new List<TrialUnit>();
        public readonly List<TrialJudgment> Judgments = new List<TrialJudgment>();
        public readonly List<string> Log = new List<string>();
        public readonly List<TrialSpeech> Speeches = new List<TrialSpeech>();
        public readonly List<TrialFx> Fx = new List<TrialFx>();
        /// <summary>주요 인물(육성한 주민)의 능력 발동 기록. 화면이 읽기만 한다.</summary>
        public readonly List<TrialSkillCast> SkillCasts = new List<TrialSkillCast>();
        public readonly List<TrialPopup> Popups = new List<TrialPopup>();
        public readonly List<TrialTrap> Traps = new List<TrialTrap>();
        public bool Over { get; protected set; }
        /// <summary>0 아군 승, 1 적 승.</summary>
        public int Winner { get; protected set; } = -1;
        public string EndReason { get; protected set; }
        public int EventsFired { get; private set; }

        protected float _weatherTimer, _eventTimer, _traitTimer, _gustUntil;
        protected int _sieges;
        protected int _nextId = 1;

        protected TrialCombat(TrialConfig cfg, ulong seed, int trialLevel, int fortressLevel, IEnumerable<string> defenses)
        {
            Cfg = cfg;
            _rng = new Pcg32(seed, 54u);
            _flavor = new Pcg32(seed ^ 0x9E3779B97F4A7C15UL, 7u);
            TrialLevel = Math.Max(1, trialLevel);
            FortressLevel = Math.Max(1, fortressLevel);
            Defenses = new HashSet<string>(defenses ?? Enumerable.Empty<string>());
        }

        // ───────────────────────── 파생 클래스가 정하는 것 ─────────────────────────

        /// <summary>그 유닛이 지금 싸우는 중인가(능력을 써도 되나).</summary>
        protected abstract bool InCombat(TrialUnit u);
        /// <summary>소환수(해골병)를 세운다.</summary>
        protected abstract void SpawnSummon(TrialUnit owner, float x, float z);
        protected abstract void Sinkhole();
        protected abstract void Siege();
        protected virtual void OnUnitDown(TrialUnit u) { }
        /// <summary>같은 편 무리(분대·구역)에서 마지막으로 누가 쓰러진 시각.</summary>
        protected virtual float LastAllyDown(TrialUnit u) => -9f;
        protected virtual bool SameGroup(TrialUnit a, TrialUnit b) => a.Squad == b.Squad;
        protected virtual float ClampZ(float z) => z;
        protected virtual void OnSupply() { }
        protected virtual void OnMadness() { }
        /// <summary>참이면 밀어내기·물러나기·다가가기를 두 유닛을 잇는 방향으로(B). 거짓이면 X축 진영 방향으로(A).</summary>
        protected virtual bool VectorMoves => false;
        /// <summary>받는 피해 배율 (B: 성벽 위 엄폐).</summary>
        protected virtual float TakenMultiplier(TrialUnit u) => 1f;
        /// <summary>광폭 웨이브 공격 보너스 (B).</summary>
        protected virtual float FrenzyBonus => 0f;
        /// <summary>전략·돌발 사건 공격 보정 (A).</summary>
        protected virtual float AtkBonus(TrialUnit u) => 0f;
        protected virtual float SpeedMultiplier(TrialUnit u) => 1f;
        protected virtual float HealMultiplier(TrialUnit u) => 1f;

        /// <summary>유닛을 만든다. statHp·statAtk는 육성(능력치)에서 온 배율.</summary>
        protected TrialUnit CreateUnit(int side, int squad, TrialClassDef def, string name, int level, string variant, IEnumerable<string> traits,
            float statHp, float statAtk, int residentId, string model)
        {
            float lv = 1f + Cfg.LevelStat * (Math.Max(1, level) - 1);
            float enemyScale = side == 1 ? 1f + Cfg.EnemyLevelScale * (TrialLevel - 1) : 1f;
            float fort = side == 0 ? 1f + Cfg.FortressHpPerLevel * (FortressLevel - 1) : 1f;
            var u = new TrialUnit
            {
                Id = _nextId++, Name = name, Class = def, Variant = variant, Side = side, Squad = squad, Level = level,
                ResidentId = residentId, Model = model ?? def.Model,
                MaxHp = def.Hp * Cfg.HpScale * lv * enemyScale * fort * statHp, Atk = def.Atk * lv * enemyScale * statAtk, Def = def.Def * lv,
                Range = def.Range, Speed = def.Speed, Cooldown = def.Cooldown, Morale = Cfg.MoraleStart,
            };
            if (traits != null) u.Traits.AddRange(traits);
            if (side == 0 && def.Row == "front" && Defenses.Contains("wall")) u.MaxHp *= 1.2f;
            if (side == 0 && def.Row != "front" && def.Range > 3f && Defenses.Contains("tower")) u.Range += 2f;
            u.Hp = u.MaxHp;
            u.Stealth = def.Ability == "ambush";
            Units.Add(u);
            return u;
        }

        /// <summary>한 스텝의 앞부분: 시간·이전 위치·날씨·재앙·특성 판정.</summary>
        protected void BeginStep(float dt)
        {
            Time += dt;
            foreach (var u in Units) { u.PrevX = u.X; u.PrevZ = u.Z; }
            _weatherTimer += dt;
            if (_weatherTimer >= Cfg.WeatherInterval) { _weatherTimer = 0f; RollWeather(false); }
            _eventTimer += dt;
            if (_eventTimer >= Cfg.EventInterval) { _eventTimer = 0f; RollEvent(null); }
            _traitTimer += dt;
            if (_traitTimer >= Cfg.TraitCheckInterval) { _traitTimer = 0f; TraitChecks(); }
        }

        /// <summary>한 스텝의 뒷부분: 겹침 밀기·함정·기록 정리.</summary>
        protected void EndStep()
        {
            Separate();
            CheckTraps();
            Trim();
        }

        protected static (float, float) Norm(float x, float z)
        {
            float l = (float)Math.Sqrt(x * x + z * z);
            return l < 1e-4f ? (0f, 0f) : (x / l, z / l);
        }

        protected static void Push(TrialUnit u, float x, float z, float distance)
        {
            var (nx, nz) = Norm(x, z);
            u.X += nx * distance;
            u.Z += nz * distance;
        }

        /// <summary>시작 날씨를 정하고 판정 카드를 남긴다.</summary>
        /// <summary>정해 두면 시작 날씨로 쓴다(부대 지도전: 지도 전체가 같은 날씨). 비우면 확률로 고른다.</summary>
        public string FixedWeather;

        protected TrialWeatherDef StartWeather()
        {
            var w = (FixedWeather != null ? Cfg.Weather(FixedWeather) : null) ?? PickWeather(null);
            Weather = w.Id;
            var j = Card("날씨", "weather");
            j.Lines.Add(("시작 날씨", w.Name));
            j.Result = w.Name;
            return w;
        }

        /// <summary>
        /// 표적과 싸운다: 돌격 중이면 돌진, 후열은 붙으면 물러나고, 사거리 밖이면 다가가고, 안이면 공격 간격마다 공격.
        /// mobile이 거짓이면(성벽 위) 움직이지 않고 사거리 안일 때만 공격한다.
        /// </summary>
        protected void Fight(TrialUnit u, TrialUnit t, float dt, bool mobile = true)
        {
            float dir = u.Side == 0 ? 1f : -1f;
            float range = EffRange(u);
            float d = Dist(u, t);

            if (u.Dashing)
            {
                MoveToward(u, t.X, t.Z, 9f, dt);
                if (Dist(u, t) <= range + 0.3f)
                {
                    u.Dashing = false;
                    float mult = Gamble(u, out bool backfire);
                    if (!backfire)
                    {
                        Hit(u, t, u.Class.AbilityPower * mult, false, "돌격");
                        if (VectorMoves) Push(t, t.X - u.X, t.Z - u.Z, 2f);
                        else t.X += dir * 2f;
                        t.StunUntil = Math.Max(t.StunUntil, Time + 0.8f);
                    }
                }
                return;
            }

            bool melee = u.Class.Range < 2.5f;
            if (!mobile)
            {
                if (d > range) return;
            }
            else if (!melee && d < 2.2f && Time >= u.RootUntil)
            {
                if (VectorMoves) { var (nx, nz) = Norm(u.X - t.X, u.Z - t.Z); MoveToward(u, u.X + nx * 2f, u.Z + nz * 2f, EffSpeed(u), dt); }
                else MoveToward(u, u.X - dir * 2f, u.Z, EffSpeed(u), dt); // 후열은 붙으면 물러난다
            }
            else if (d > range)
            {
                if (Time >= u.RootUntil)
                {
                    if (VectorMoves) { var (nx, nz) = Norm(t.X - u.X, t.Z - u.Z); MoveToward(u, t.X - nx * range * 0.8f, t.Z - nz * range * 0.8f, EffSpeed(u), dt); }
                    else MoveToward(u, t.X - Math.Sign(t.X - u.X) * range * 0.8f, t.Z, EffSpeed(u), dt);
                }
                return;
            }

            u.AttackTimer -= dt * AttackSpeed(u);
            if (u.AttackTimer > 0f) return;
            u.AttackTimer = u.Cooldown;
            Attack(u, t);
        }

        protected void Attack(TrialUnit u, TrialUnit t)
        {
            u.AttackCount++;
            u.LastAttackTime = Time;
            float mult = 1f;
            string tag = null;
            if (u.Stealth) { mult *= u.Class.AbilityPower; tag = "기습"; u.Stealth = false; }
            if (u.Class.Ability == "dive" && u.DiveReady) { mult *= u.Class.AbilityPower; tag = "급강하"; u.DiveReady = false; Say(u, "dive", t, 0.4f); }
            bool ranged = u.Class.Range >= 2.5f;
            if (ranged) Fx.Add(new TrialFx { Kind = "arrow", X = u.X, Z = u.Z, X2 = t.X, Z2 = t.Z, Time = Time });
            Hit(u, t, mult, ranged, tag);
            if (u.Class.Ability == "cleave")
            {
                var other = Units.Where(e => e.Side != u.Side && e.Alive && e != t && Dist(e, t) <= 1.5f).OrderBy(e => e.Id).FirstOrDefault();
                if (other != null) Hit(u, other, u.Class.AbilityPower, false, "베기");
            }
        }

        // ───────────────────────── 능력 ─────────────────────────

        protected void Ability(TrialUnit u, float dt)
        {
            var c = u.Class;
            if (c.Ability == "entangle") // 패시브: 주변 아군 회복
                foreach (var a in Units)
                    if (a.Side == u.Side && a.Alive && Dist(a, u) <= 4f) a.Hp = Math.Min(a.MaxHp, a.Hp + 2f * W().HealMultiplier * (Weather == "rain" ? 1.5f : 1f) * dt);
            if (c.AbilityCooldown <= 0f) return;
            u.AbilityTimer -= dt;
            if (u.AbilityTimer > 0f) return;
            bool used = false;
            switch (c.Ability)
            {
                case "volley": used = Volley(u); break;
                case "heal": used = Heal(u); break;
                case "summon": used = Summon(u); break;
                case "hymn": used = Hymn(u); break;
                case "bomb": used = Bomb(u); break;
                case "aegis": used = Aegis(u); break;
                case "entangle": used = Entangle(u); break;
                case "charge": used = u.Variant == "dragon" ? Breath(u) : Charge(u); break;
            }
            u.AbilityTimer = used ? c.AbilityCooldown : 0.5f;
            if (used && u.Side == 0 && u.ResidentId != 0 && !u.Summoned)
                SkillCasts.Add(new TrialSkillCast { Unit = u, Ability = c.Ability, Time = Time });
        }

        bool Volley(TrialUnit u)
        {
            var t = u.Target;
            if (t == null || !t.Alive || Dist(u, t) > EffRange(u) || !InCombat(u)) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            if (u.Variant == "mage")
            {
                if (_rng.Chance(W().BombFizzle))
                {
                    Fx.Add(new TrialFx { Kind = "fizzle", X = t.X, Z = t.Z, Time = Time });
                    Pop(u, "불발", "info");
                    AddLog($"{u.Name}의 화염구가 비에 꺼졌다.");
                    return true;
                }
                Fx.Add(new TrialFx { Kind = "boom", X = t.X, Z = t.Z, Radius = 1.5f, Time = Time });
                foreach (var e in Units.Where(e => e.Side != u.Side && e.Alive && Dist(e, t) <= 1.5f).ToList()) Hit(u, e, u.Class.AbilityPower * mult, true, "화염구", true);
            }
            else
            {
                Fx.Add(new TrialFx { Kind = "arrow", X = u.X, Z = u.Z, X2 = t.X, Z2 = t.Z, Time = Time });
                Hit(u, t, u.Class.AbilityPower * 1.4f * mult, true, "조준 사격");
            }
            return true;
        }

        bool Heal(TrialUnit u)
        {
            var t = Units.Where(a => a.Side == u.Side && a.Alive && a.HpRatio < 0.95f && Dist(a, u) <= EffRange(u)).OrderBy(a => a.HpRatio).ThenBy(a => a.Id).FirstOrDefault();
            if (t == null) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            float amount = u.Class.AbilityPower * W().HealMultiplier * mult * (1f + Cfg.LevelStat * (u.Level - 1));
            DoHeal(t, amount);
            Fx.Add(new TrialFx { Kind = "heal", X = t.X, Z = t.Z, Time = Time });
            if (t.HpRatio < 0.5f) Say(u, "heal", t, 0.35f);
            return true;
        }

        bool Summon(TrialUnit u)
        {
            if (!InCombat(u)) return false;
            int mine = Units.Count(s => s.Summoned && s.Side == u.Side && s.Alive && SameGroup(s, u));
            if (mine >= 3) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            int n = mult > 1.5f ? 2 : 1;
            for (int i = 0; i < n; i++) SpawnSummon(u, u.X + (u.Side == 0 ? 1.5f : -1.5f), u.Z + (i - 0.5f) * 0.8f);
            Say(u, "summon", null, 0.5f);
            return true;
        }


        bool Hymn(TrialUnit u)
        {
            if (!InCombat(u)) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            foreach (var a in Units.Where(a => a.Side == u.Side && a.Alive && Dist(a, u) <= 6f).ToList())
            {
                DoHeal(a, u.Class.AbilityPower * mult);
                a.Morale = Math.Min(100f, a.Morale + 15f);
                a.ConfuseUntil = 0f;
                if (a.Fleeing && _rng.Chance(0.5)) { a.Fleeing = false; Say(a, "rally", u, 0.8f); }
            }
            Fx.Add(new TrialFx { Kind = "heal", X = u.X, Z = u.Z, Radius = 6f, Time = Time });
            Say(u, "hymn", null, 0.5f);
            return true;
        }

        bool Bomb(TrialUnit u)
        {
            var center = Units.Where(e => e.Side != u.Side && e.Alive && !e.Stealth && Dist(e, u) <= EffRange(u))
                .OrderByDescending(e => Units.Count(o => o.Side == e.Side && o.Alive && Dist(o, e) <= 1.5f)).ThenBy(e => e.Id).FirstOrDefault();
            if (center == null) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            u.AttackCount++;
            u.LastAttackTime = Time;
            if (_rng.Chance(W().BombFizzle))
            {
                Fx.Add(new TrialFx { Kind = "fizzle", X = center.X, Z = center.Z, Time = Time });
                Pop(u, "불발", "info");
                AddLog($"{u.Name}의 폭탄 심지가 비에 젖었다.");
                return true;
            }
            float r = mult > 1.5f ? 2.4f : 1.5f;
            Fx.Add(new TrialFx { Kind = "boom", X = center.X, Z = center.Z, Radius = r, Time = Time });
            foreach (var e in Units.Where(e => e.Side != u.Side && e.Alive && Dist(e, center) <= r).ToList())
                Damage(u, e, (u.Class.AbilityPower + u.Atk * 0.5f) * mult, "폭탄");
            if (u.AttackCount % 4 == 0)
            {
                float tx = (u.X + center.X) * 0.5f;
                Traps.Add(new TrialTrap { X = tx, Z = center.Z, OwnerSide = u.Side, Damage = 25f, Root = 1.5f });
                Fx.Add(new TrialFx { Kind = "trap", X = tx, Z = center.Z, Time = Time });
            }
            Say(u, "bomb", null, 0.25f);
            return true;
        }

        bool Aegis(TrialUnit u)
        {
            var t = Units.Where(a => a.Side == u.Side && a.Alive && Dist(a, u) <= 3f && a.HpRatio < 0.8f).OrderBy(a => a.HpRatio).ThenBy(a => a.Id).FirstOrDefault();
            if (t == null) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            DoHeal(t, u.Class.AbilityPower * mult);
            Fx.Add(new TrialFx { Kind = "heal", X = t.X, Z = t.Z, Time = Time });
            Say(u, "aegis", t, 0.3f);
            return true;
        }

        bool Entangle(TrialUnit u)
        {
            var center = Units.Where(e => e.Side != u.Side && e.Alive && !e.Stealth && e.Class.Row != "air" && Dist(e, u) <= EffRange(u))
                .OrderByDescending(e => Units.Count(o => o.Side == e.Side && o.Alive && Dist(o, e) <= 2f)).ThenBy(e => e.Id).FirstOrDefault();
            if (center == null) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            foreach (var e in Units.Where(e => e.Side != u.Side && e.Alive && e.Class.Row != "air" && Dist(e, center) <= 2f))
                e.RootUntil = Math.Max(e.RootUntil, Time + u.Class.AbilityPower * mult);
            Fx.Add(new TrialFx { Kind = "roots", X = center.X, Z = center.Z, Radius = 2f, Time = Time });
            Say(u, "entangle", null, 0.35f);
            return true;
        }

        bool Charge(TrialUnit u)
        {
            var t = u.Target;
            if (t == null || !t.Alive || Dist(u, t) < 3f || !InCombat(u)) return false;
            u.Dashing = true;
            Fx.Add(new TrialFx { Kind = "charge", X = u.X, Z = u.Z, X2 = t.X, Z2 = t.Z, Time = Time });
            Say(u, "charge", t, 0.5f);
            return true;
        }

        bool Breath(TrialUnit u)
        {
            float dir = u.Side == 0 ? 1f : -1f;
            var hits = Units.Where(e => e.Side != u.Side && e.Alive && (e.X - u.X) * dir > 0f && (e.X - u.X) * dir <= 4.5f && Math.Abs(e.Z - u.Z) <= 1.6f).ToList();
            if (hits.Count == 0) return false;
            float mult = Gamble(u, out bool backfire);
            if (backfire) return true;
            Fx.Add(new TrialFx { Kind = "breath", X = u.X, Z = u.Z, X2 = u.X + dir * 4.5f, Z2 = u.Z, Time = Time });
            foreach (var e in hits) Damage(u, e, u.Atk * 1.3f * mult, "브레스");
            Say(u, "charge", null, 0.4f);
            return true;
        }

        /// <summary>과적재 도박: 대박이면 ×2.5, 역효과면 자기에게 피해(효과 취소). 판정 카드를 남긴다.</summary>
        protected float Gamble(TrialUnit u, out bool backfire)
        {
            backfire = false;
            if (!u.Has("gambler")) return 1f;
            int roll = D100();
            int jackpot = Pct(Cfg.GamblerJackpot), bust = Pct(Cfg.GamblerBackfire);
            if (roll <= bust)
            {
                backfire = true;
                var j = Card($"과적재 도박 · {u.Name}", "trait");
                j.Lines.Add(("역효과", $"{bust}% 이하"));
                Roll(j, roll, bust, true, "자폭!");
                Damage(null, u, u.MaxHp * 0.25f, "역효과");
                Fx.Add(new TrialFx { Kind = "boom", X = u.X, Z = u.Z, Radius = 0.8f, Time = Time });
                Say(u, "backfire");
                return 0f;
            }
            if (roll <= bust + jackpot)
            {
                var j = Card($"과적재 도박 · {u.Name}", "trait");
                j.Lines.Add(("대박", $"{bust + 1}~{bust + jackpot}"));
                Roll(j, roll, bust + jackpot, true, "대박 ×2.5");
                Say(u, "jackpot");
                return 2.5f;
            }
            return 1f;
        }

        // ───────────────────────── 표적·이동 ─────────────────────────


        protected void MoveToward(TrialUnit u, float x, float z, float speed, float dt)
        {
            float dx = x - u.X, dz = z - u.Z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d < 1e-3f) return;
            float step = Math.Min(d, speed * dt);
            u.X += dx / d * step;
            u.Z = ClampZ(u.Z + dz / d * step);
            if (u.Class.Row == "air") u.Y = 2f + 0.3f * (float)Math.Sin(Time * 3f + u.Id);
        }

        protected void Separate()
        {
            for (int i = 0; i < Units.Count; i++)
            {
                var a = Units[i];
                if (!a.Alive || a.Class.Row == "air") continue;
                for (int k = i + 1; k < Units.Count; k++)
                {
                    var b = Units[k];
                    if (!b.Alive || b.Class.Row == "air") continue;
                    float dx = b.X - a.X, dz = b.Z - a.Z;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (d >= 0.7f) continue;
                    if (d < 1e-4f) { dz = 1f; d = 1f; }
                    float push = (0.7f - d) * 0.5f;
                    a.X -= dx / d * push; a.Z -= dz / d * push;
                    b.X += dx / d * push; b.Z += dz / d * push;
                }
            }
        }

        protected void CheckTraps()
        {
            for (int i = Traps.Count - 1; i >= 0; i--)
            {
                var t = Traps[i];
                var victim = Units.FirstOrDefault(u => u.Side != t.OwnerSide && u.Alive && u.Class.Row != "air" && Math.Abs(u.X - t.X) <= 0.8f && Math.Abs(u.Z - t.Z) <= 0.8f);
                if (victim == null) continue;
                Traps.RemoveAt(i);
                Fx.Add(new TrialFx { Kind = "trap", X = t.X, Z = t.Z, Time = Time });
                victim.RootUntil = Math.Max(victim.RootUntil, Time + t.Root);
                Damage(null, victim, t.Damage, "함정");
                AddLog($"{victim.Name}이(가) 함정을 밟았다.");
            }
        }

        // ───────────────────────── 피해 ─────────────────────────

        /// <summary>명중 판정 → 피해. ranged면 날씨 명중 보정, 공중 표적에 추가 피해.</summary>
        protected void Hit(TrialUnit src, TrialUnit dst, float mult, bool ranged, string tag, bool area = false)
        {
            if (!dst.Alive) return;
            float acc = Cfg.BaseAccuracy;
            if (ranged)
            {
                acc += W().RangedAccuracy;
                if (src.Side == 0 && Defenses.Contains("tower")) acc += 0.1f;
                if (Time < _gustUntil) acc -= 0.3f;
            }
            if (!area && !_rng.Chance(Math.Max(0.05f, acc)))
            {
                Pop(dst, "빗나감", "miss");
                return;
            }
            float crit = src.Class.Ability == "ambush" ? 0.25f + W().RogueCrit : 0.05f;
            bool isCrit = _rng.Chance(crit);
            float atk = src.Atk * AtkMultiplier(src) * mult * (isCrit ? 2f : 1f);
            if (ranged && dst.Class.Row == "air") atk *= Cfg.FlyerTakenFromRanged;
            Damage(src, dst, atk, tag, isCrit);
        }

        protected void Damage(TrialUnit src, TrialUnit dst, float raw, string tag, bool crit = false)
        {
            if (!dst.Alive) return;
            float def = dst.Def * (dst.Raging ? 0.5f : 1f);
            float dmg = Math.Max(1f, raw - def * Cfg.DefenseFactor);
            dmg *= 1f + Cfg.DamageSpread * (float)(_rng.NextDouble() * 2.0 - 1.0);
            if (Units.Any(p => p.Side == dst.Side && p.Alive && p.Class.Ability == "aegis" && Dist(p, dst) <= 3f)) dmg *= 0.85f;
            if (src != null) dmg *= 0.9f + src.Morale / 500f;
            dmg *= TakenMultiplier(dst);
            dst.Hp -= dmg;
            if (src != null) { src.DamageDealt += dmg; dst.LastHitBy = src; }
            dst.Stealth = false;
            Pop(dst, (crit ? "치명! " : "") + Math.Ceiling(dmg), crit ? "crit" : "dmg");
            if (dst.Hp > 0f)
            {
                if (!dst.LowHpSaid && dst.HpRatio < 0.3f) { dst.LowHpSaid = true; Say(dst, "lowHp", null, 0.6f); }
                return;
            }
            dst.Hp = 0f;
            dst.Down = true;
            OnUnitDown(dst);
            if (src != null) { src.Kills++; Say(src, "kill", dst, 0.35f); }
            AddLog(src != null ? $"{src.Name}이(가) {dst.Name}을(를) 쓰러뜨렸다{(tag != null ? $" ({tag})" : "")}." : $"{dst.Name}이(가) 쓰러졌다{(tag != null ? $" ({tag})" : "")}.");
            if (!dst.Summoned)
            {
                var mourner = Units.Where(a => a.Side == dst.Side && a.Alive && !a.Summoned && Dist(a, dst) <= 6f).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
                if (mourner != null) Say(mourner, "allyDown", dst, 0.6f);
                foreach (var a in Units.Where(a => a.Side == dst.Side && a.Alive && Dist(a, dst) <= 6f)) a.Morale = Math.Max(0f, a.Morale - (a.Friends.Contains(dst.ResidentId) ? 20f : 8f));
                var raiser = Units.FirstOrDefault(n => n.Side != dst.Side && n.Alive && n.Class.Ability == "summon" && Dist(n, dst) <= 6f);
                if (raiser != null && _rng.Chance(0.25) && Units.Count(s => s.Summoned && SameGroup(s, raiser) && s.Alive) < 3)
                {
                    SpawnSummon(raiser, dst.X, dst.Z);
                    AddLog($"{raiser.Name}이(가) 쓰러진 {dst.Name}을(를) 해골병으로 일으켰다.");
                }
            }
        }

        protected void DoHeal(TrialUnit t, float amount)
        {
            if (!t.Alive) return;
            float before = t.Hp;
            t.Hp = Math.Min(t.MaxHp, t.Hp + amount * HealMultiplier(t));
            if (t.Hp - before >= 1f) Pop(t, "+" + Math.Ceiling(t.Hp - before), "heal");
        }

        // ───────────────────────── 특성 ─────────────────────────

        protected void TraitChecks()
        {
            foreach (var u in Units.ToList())
            {
                if (!u.Alive || u.Summoned) continue;
                if (u.Has("berserk") && !u.Raging && u.HpRatio < Cfg.BerserkHpThreshold) Rage(u, $"체력 {Pct(u.HpRatio)}% < {Pct(Cfg.BerserkHpThreshold)}%");
                if (u.Fleeing)
                {
                    bool bard = Units.Any(b => b.Side == u.Side && b.Alive && b.Class.Ability == "hymn" && Dist(b, u) <= 6f);
                    if ((u.HpRatio > 0.5f || bard) && _rng.Chance(0.25)) { u.Fleeing = false; Say(u, "rally", null, 0.9f); AddLog($"{u.Name}이(가) 마음을 다잡고 돌아섰다."); }
                    continue;
                }
                if (!u.Has("coward") || u.Has("brave")) continue;
                bool trigger = u.HpRatio < Cfg.CowardHpThreshold || Time - LastAllyDown(u) < 1.5f;
                if (!trigger || Time - u.LastFleeCard < 3f) continue;
                FleeCheck(u, Cfg.CowardFleeChance, u.HpRatio < Cfg.CowardHpThreshold ? $"체력 {Pct(u.HpRatio)}%" : "분대원이 쓰러짐");
            }
        }

        protected void FleeCheck(TrialUnit u, float baseChance, string reason)
        {
            u.LastFleeCard = Time;
            u.HadFleeCheck = true;
            var j = Card($"겁쟁이 · {u.Name}", "trait");
            j.Lines.Add(("계기", reason));
            float p = baseChance;
            j.Lines.Add(("기본 도주", $"{Pct(baseChance)}%"));
            if (Math.Abs(W().FleeMultiplier - 1f) > 1e-3f) { p *= W().FleeMultiplier; j.Lines.Add(($"날씨 {W().Name}", $"×{W().FleeMultiplier:0.##}")); }
            var friend = Units.FirstOrDefault(f => f.Side == u.Side && f.Alive && SameGroup(f, u) && u.Friends.Contains(f.ResidentId) && f.ResidentId != 0);
            if (friend != null) { p *= Cfg.FriendFleeMultiplier; j.Lines.Add(($"친구 {friend.Name} 곁", $"×{Cfg.FriendFleeMultiplier:0.##}")); }
            if (Units.Any(b => b.Side == u.Side && b.Alive && b.Class.Ability == "hymn" && Dist(b, u) <= 6f)) { p *= Cfg.BardFleeMultiplier; j.Lines.Add(("음유시인의 노래", $"×{Cfg.BardFleeMultiplier:0.##}")); }
            if (u.Morale < 40f) { p *= 1.5f; j.Lines.Add(($"사기 {Math.Round(u.Morale)}", "×1.5")); }
            int need = Pct(p);
            int roll = D100();
            bool flee = roll <= need;
            Roll(j, roll, need, flee, flee ? "도주!" : "버텼다");
            if (!flee) return;
            u.Fleeing = true;
            u.FledOnce = true;
            Say(u, "flee");
            AddLog($"{u.Name}이(가) 겁에 질려 달아난다!");
        }

        protected void Rage(TrialUnit u, string reason)
        {
            if (u.Raging) return;
            u.Raging = true;
            u.RagedOnce = true;
            u.Fleeing = false;
            var j = Card($"광폭화 · {u.Name}", "trait");
            j.Lines.Add(("계기", reason));
            j.Lines.Add(("공격", $"+{Pct(Cfg.BerserkAtk)}%"));
            j.Lines.Add(("방어", "−50%"));
            j.Result = "광폭화!";
            Say(u, "rage");
            AddLog($"{u.Name}이(가) 광폭화했다!");
        }

        // ───────────────────────── 날씨 ─────────────────────────

        public void RollWeather(bool force)
        {
            var j = Card("날씨 변화 판정", "weather");
            j.Lines.Add(("지금", W().Name));
            int need = force ? 100 : Pct(Cfg.WeatherChangeChance);
            int roll = force ? 1 : D100();
            bool change = roll <= need;
            if (!change) { Roll(j, roll, need, false, "그대로"); return; }
            var next = PickWeather(Weather);
            foreach (var w in Cfg.Weathers.Where(w => w.Id != Weather)) j.Lines.Add((w.Name, $"가중치 {w.Weight:0.#}"));
            Roll(j, roll, need, true, "→ " + next.Name);
            Weather = next.Id;
            AddLog($"날씨가 바뀌었다: {next.Name}");
            var speaker = Units.Where(u => u.Side == 0 && u.Alive && !u.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
            if (speaker != null && next.Line != null) Say(speaker, next.Line, null, 1f, true);
            foreach (var s in Units.Where(u => u.Alive && u.Has("stormkin") && (Weather == "rain" || Weather == "wind"))) Pop(s, "폭풍 친화!", "info");
        }

        protected TrialWeatherDef PickWeather(string except)
        {
            var pool = Cfg.Weathers.Where(w => w.Id != except).ToList();
            float total = pool.Sum(w => w.Weight);
            double r = _rng.NextDouble() * total;
            foreach (var w in pool) { r -= w.Weight; if (r < 0) return w; }
            return pool[pool.Count - 1];
        }

        protected TrialWeatherDef W() => Cfg.Weather(Weather) ?? Cfg.Weathers[0];

        // ───────────────────────── 재앙·돌발 ─────────────────────────

        /// <summary>재앙 판정: 발생(기본 확률) → 날씨 가중치로 종류 → 효과. id를 주면 그 이벤트를 바로 일으킨다(시험용).</summary>
        public void RollEvent(string forced)
        {
            TrialEventDef ev;
            if (forced == null)
            {
                var j = Card("재앙 발생 판정", "event");
                j.Lines.Add(("날씨", W().Name));
                int need = Pct(Cfg.EventChance), roll = D100();
                if (roll > need) { Roll(j, roll, need, false, "조용하다"); return; }
                float total = Cfg.Events.Sum(e => Weight(e));
                foreach (var e in Cfg.Events) j.Lines.Add((e.Name, $"{Weight(e):0.0#} ({Pct(Weight(e) / total)}%)"));
                double r = _rng.NextDouble() * total;
                ev = Cfg.Events[Cfg.Events.Count - 1];
                foreach (var e in Cfg.Events) { r -= Weight(e); if (r < 0) { ev = e; break; } }
                Roll(j, roll, need, true, ev.Name + "!");
            }
            else ev = Cfg.Events.Find(e => e.Id == forced) ?? Cfg.Events[0];
            EventsFired++;
            AddLog($"[재앙] {ev.Name}");
            switch (ev.Id)
            {
                case "lightning": Lightning(); break;
                case "sinkhole": Sinkhole(); break;
                case "pulse": Pulse(); break;
                case "siege": _sieges++; Siege(); break;
                case "gust": Gust(); break;
            }
        }

        /// <summary>참이면 적 증원을 부르는 재앙(공성 돌격)을 고르지 않는다 — 부대 지도전의 교전처럼 적 수가 지도에서 정해질 때.</summary>
        public bool NoSpawnEvents;

        float Weight(TrialEventDef e) => e.Id == "siege" && (NoSpawnEvents || _sieges >= Cfg.SiegeMax) ? 0f : e.WeatherWeight.TryGetValue(Weather, out var w) ? w : 1f;

        void Lightning()
        {
            Fx.Add(new TrialFx { Kind = "flash", Time = Time });
            int strikes = _rng.Range(Cfg.LightningStrikesMin, Cfg.LightningStrikesMax + 1);
            for (int s = 0; s < strikes; s++)
            {
                var pool = Units.Where(u => u.Alive && !u.Summoned).ToList();
                if (pool.Count == 0) return;
                var weights = pool.Select(u => LightningWeight(u)).ToList();
                float total = weights.Sum();
                double r = _rng.NextDouble() * total;
                int pick = pool.Count - 1;
                for (int i = 0; i < pool.Count; i++) { r -= weights[i]; if (r < 0) { pick = i; break; } }
                var t = pool[pick];
                var j = Card($"낙뢰 {s + 1}/{strikes} → {t.Name}", "event");
                var why = new List<string>();
                if (t.Has("rod")) why.Add($"피뢰침 ×{Cfg.LightningRodWeight:0.#}");
                if (t.Class.Metal) why.Add($"금속 갑옷 ×{Cfg.MetalWeight:0.#}");
                if (t.Class.Row == "air") why.Add($"공중 ×{Cfg.FlyerLightningWeight:0.#}");
                j.Lines.Add(("표적 가중치", $"{weights[pick]:0.0} / 합 {total:0.0} ({Pct(weights[pick] / total)}%)"));
                if (why.Count > 0) j.Lines.Add(("이유", string.Join(", ", why)));
                Fx.Add(new TrialFx { Kind = "bolt", X = t.X, Z = t.Z, Time = Time });
                if (t.Has("rod"))
                {
                    int need = Pct(Cfg.RodChargeChance), roll = D100();
                    bool charge = roll <= need;
                    if (!charge && t.Has("lucky")) { roll = D100(); charge = roll <= need; j.Lines.Add(("행운아", "다시 굴림")); }
                    Roll(j, roll, need, charge, charge ? "충전! 공격 +60% 8초" : "감전");
                    if (charge)
                    {
                        t.ChargedUntil = Time + 8f;
                        t.WasCharged = true;
                        DoHeal(t, t.MaxHp * 0.1f);
                        Pop(t, "충전!", "info");
                        Say(t, "charged");
                        continue;
                    }
                    t.WasStruck = true;
                    t.StunUntil = Time + 2f;
                    Damage(null, t, t.MaxHp * 0.3f, "낙뢰");
                    Say(t, "struck", null, 0.8f);
                }
                else
                {
                    if (t.Has("lucky"))
                    {
                        int roll = D100();
                        bool dodge = roll <= 50;
                        Roll(j, roll, 50, dodge, dodge ? "행운아: 아슬아슬 비켜감" : "직격");
                        if (dodge) continue;
                    }
                    else j.Result = "직격";
                    t.WasStruck = true;
                    t.StunUntil = Time + 1.5f;
                    Damage(null, t, Cfg.LightningDamage, "낙뢰");
                    Say(t, "struck", null, 0.7f);
                }
            }
        }

        float LightningWeight(TrialUnit u)
        {
            float w = 1f;
            if (u.Has("rod")) w *= Cfg.LightningRodWeight;
            if (u.Class.Metal) w *= Cfg.MetalWeight;
            if (u.Class.Row == "air") w *= Cfg.FlyerLightningWeight;
            return w;
        }


        void Pulse()
        {
            float madMul = Weather == "fog" ? 1.6f : Weather == "clear" ? 0.6f : 1f;
            int need = Pct(Math.Min(0.95f, Cfg.MadnessChance * madMul)), roll = D100();
            bool madness = roll <= need;
            var j = Card("보급 / 광기 파동", "event");
            j.Lines.Add(("광기 확률", $"{Pct(Cfg.MadnessChance)}% × 날씨 {madMul:0.#}"));
            Roll(j, roll, need, madness, madness ? "광기 파동!" : "보급 도착!");
            if (!madness)
            {
                foreach (var a in Units.Where(a => a.Side == 0 && a.Alive)) { DoHeal(a, a.MaxHp * Cfg.SupplyHeal); a.Morale = Math.Min(100f, a.Morale + 20f); }
                OnSupply();
                Fx.Add(new TrialFx { Kind = "heal", X = 6f, Z = 0f, Radius = 20f, Time = Time });
                var s = Units.Where(a => a.Side == 0 && a.Alive && !a.Summoned).OrderBy(_ => _flavor.NextUInt()).FirstOrDefault();
                if (s != null) Say(s, "supply", null, 1f, true);
                return;
            }
            Fx.Add(new TrialFx { Kind = "flash", Time = Time });
            OnMadness();
            int shown = 0;
            foreach (var u in Units.Where(u => u.Alive && !u.Summoned).ToList())
            {
                string line = null;
                if (u.Has("brave")) continue;
                if (u.Has("berserk")) { Rage(u, "광기 파동"); line = "광폭화"; }
                else if (u.Has("coward"))
                {
                    int n = Pct(Cfg.CowardFleeOnMadness), r = D100();
                    if (r <= n) { u.Fleeing = true; u.FledOnce = true; Say(u, "flee"); line = $"겁쟁이 d100 {r}/{n} 도주"; }
                    else line = $"겁쟁이 d100 {r}/{n} 버팀";
                }
                else
                {
                    int n = Pct(Cfg.ConfuseChance), r = D100();
                    if (r <= n) { u.ConfuseUntil = Time + 4f; u.Target = null; Say(u, "confused", null, 0.7f); line = $"d100 {r}/{n} 혼란"; }
                }
                if (line != null && shown++ < 8) j.Lines.Add((u.Name, line));
            }
        }


        void Gust()
        {
            _gustUntil = Time + 3f;
            Fx.Add(new TrialFx { Kind = "gust", Time = Time });
            var j = Card("돌풍", "event");
            j.Lines.Add(("원거리 명중", "−30% (3초)"));
            int n = 0;
            foreach (var f in Units.Where(f => f.Alive && f.Class.Row == "air"))
            {
                f.X += f.Side == 0 ? -4f : 4f;
                f.StunUntil = Math.Max(f.StunUntil, Time + 1f);
                Say(f, "gust", null, 0.6f);
                n++;
            }
            j.Result = n > 0 ? $"비행 유닛 {n} 밀려남" : "화살이 흩날린다";
        }

        // ───────────────────────── 보정 ─────────────────────────

        protected float AtkMultiplier(TrialUnit u)
        {
            float m = 1f;
            if (u.Raging) m += Cfg.BerserkAtk;
            if (Time < u.ChargedUntil) m += 0.6f;
            if (u.Has("stormkin") && (Weather == "rain" || Weather == "wind")) m += Cfg.StormKinAtk;
            if (Time < u.FrenzyUntil) m += FrenzyBonus;
            m += AtkBonus(u);
            return Math.Max(0.2f, m);
        }

        protected float AttackSpeed(TrialUnit u) => Units.Any(b => b.Side == u.Side && b != u && b.Alive && b.Class.Ability == "hymn" && Dist(b, u) <= 6f) ? 1.2f : 1f;

        protected float EffSpeed(TrialUnit u)
        {
            float s = u.Speed;
            if (u.Class.Row == "air") s *= W().FlyerSpeed;
            s *= SpeedMultiplier(u);
            if (Time < u.RootUntil) s = 0f;
            return s;
        }

        protected float EffRange(TrialUnit u) => u.Range < 2.5f ? u.Range : u.Range * W().RangeMultiplier;

        protected static float Dist(TrialUnit a, TrialUnit b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        protected static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        protected static int Pct(float p) => (int)Math.Round(Math.Max(0f, Math.Min(1f, p)) * 100f);
        protected int D100() => _rng.Range(1, 101);

        // ───────────────────────── 기록 ─────────────────────────

        protected TrialJudgment Card(string title, string kind)
        {
            var j = new TrialJudgment { Time = Time, Title = title, Kind = kind };
            Judgments.Add(j);
            return j;
        }

        protected static void Roll(TrialJudgment j, int roll, int need, bool ok, string result)
        {
            j.HasRoll = true;
            j.Roll = roll;
            j.Need = need;
            j.Ok = ok;
            j.Result = result;
        }

        protected void Pop(TrialUnit u, string text, string kind) => Popups.Add(new TrialPopup { Unit = u, Text = text, Kind = kind, Time = Time });

        public void AddLog(string line) => Log.Add($"{(int)Time / 60}:{(int)Time % 60:00} {line}");

        /// <summary>대사: 직업 → 특성 → 누구나 순으로 맞는 줄. 사람마다 3초 간격.</summary>
        protected void Say(TrialUnit u, string trigger, TrialUnit other = null, float chance = 1f, bool force = false)
        {
            if (u == null || (!force && Time - u.LastSpeech < 3f)) return;
            if (chance < 1f && _flavor.NextDouble() >= chance) return;
            var set = Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only == u.Class.Id)
                      ?? Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only != null && u.Traits.Contains(l.Only))
                      ?? Cfg.Lines.FirstOrDefault(l => l.Trigger == trigger && l.Only == null);
            if (set == null || set.Lines.Count == 0) return;
            string text = string.Format(set.Lines[(int)(_flavor.NextUInt() % (uint)set.Lines.Count)], u.Name, other?.Name ?? "");
            u.LastSpeech = Time;
            Speeches.Add(new TrialSpeech { Unit = u, Text = text, Time = Time });
            Log.Add($"{(int)Time / 60}:{(int)Time % 60:00} {u.Name}: {text}");
        }

        protected void Trim()
        {
            float keep = Time - 4f;
            Fx.RemoveAll(f => f.Time < keep);
            Popups.RemoveAll(p => p.Time < Time - 1.5f);
            Speeches.RemoveAll(s => s.Time < Time - 3f);
            if (Log.Count > 300) Log.RemoveRange(0, Log.Count - 300);
            if (Judgments.Count > 200) Judgments.RemoveRange(0, Judgments.Count - 200);
        }

    }
}
