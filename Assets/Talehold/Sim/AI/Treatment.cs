using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 치료 (04 4.6 단계 9b, 03 3.9, 2026-11-24): 환자 고르기(선택기 patient), 치료 시간, 치료를 마쳤을 때의 부상 경과.
    /// 부상의 매일 판정과 회복은 Combat.InjurySystem(정시 단계)이 한다.
    /// </summary>
    public static class Treatment
    {
        /// <summary>입력·gate의 self.injury (04 4.4): 경상 0.4, 중상 0.8, 빈사 1.</summary>
        public static float InjuryInput(InjuryLevel level) =>
            level == InjuryLevel.Dying ? 1f : level == InjuryLevel.Severe ? 0.8f : level == InjuryLevel.Light ? 0.4f : 0f;

        /// <summary>치료할 수 있는 사람: 치료 기술 1 이상, 또는 주 기술이 치료 기술인 직무. 중상 이상이면 못 한다.</summary>
        public static bool CanTreat(GameData data, Character c)
        {
            if (c.Status != CharacterStatus.Active || c.Injury >= InjuryLevel.Severe) return false;
            string skill = data.Balance.Treatment.Skill;
            return (c.Skill(skill)?.Level ?? 0) >= 1 || data.Job(c.JobId ?? JobKinds.None)?.Skill == skill;
        }

        /// <summary>이 사람을 지금 누가 치료하고 있나(곁에 도착해 수행 중). 빈사 시한이 멈춘다.</summary>
        public static bool BeingTreated(World world, Character patient) => Treater(world, patient, performingOnly: true) != null;

        static Character Treater(World world, Character patient, bool performingOnly)
        {
            foreach (var o in world.Characters.Present())
            {
                var a = o.Action;
                if (o == patient || a == null || a.Completed || a.Def.Exec?.Kind != ExecKinds.Treat) continue;
                if (a.Target != patient.Id || (performingOnly && !a.Performing)) continue;
                return o;
            }
            return null;
        }

        /// <summary>의무실에서 치료를 기다리는 중인가: L9처럼 치료 장소에서 수행 중인 행동.</summary>
        static bool WaitingAtPlace(GameData data, Character c) =>
            c.Action != null && !c.Action.Completed && c.Action.Performing && c.Action.Def.Exec?.Place == data.Balance.Treatment.Place;

        /// <summary>환자: 자기 말고 Active, 치료받지 않은 부상자 가운데 빈사(어디서든) 또는 의무실에서 기다리는 사람. 다른 사람이 맡은 환자는 뺀다.</summary>
        public static bool IsPatient(World world, GameData data, Character self, Character t) =>
            t.Id != self.Id && t.Status == CharacterStatus.Active && t.Injury != InjuryLevel.None && !t.InjuryTreated
            && (t.Injury == InjuryLevel.Dying || WaitingAtPlace(data, t))
            && Treater(world, t, performingOnly: false) is var other && (other == null || other == self);

        public static int PatientCount(World world, GameData data, Character self) =>
            world.Characters.Present().Count(t => IsPatient(world, data, self, t));

        /// <summary>gate count('healers'): 나 말고 치료할 수 있는 주민 수 (L9: 기다려도 올 사람이 있어야 간다).</summary>
        public static int HealerCount(World world, GameData data, Character self) =>
            world.Characters.Present().Count(o => o.Id != self.Id && CanTreat(data, o));

        /// <summary>
        /// 긴급 인터럽트 (04 단계 9b): 치료할 수 있는 사람이 아직 알아채지 못한 새 빈사 환자가 있으면 한 번 참.
        /// 자던 치유사도 깨서 다시 고른다(고르는 것은 점수가 정한다).
        /// </summary>
        public static bool NewEmergency(World world, GameData data, Character self)
        {
            if (!CanTreat(data, self)) return false;
            int newest = 0;
            foreach (var t in world.Characters.Present())
                if (t.Injury == InjuryLevel.Dying && t.InjuryFact.Value > newest && IsPatient(world, data, self, t)) newest = t.InjuryFact.Value;
            if (newest <= self.PatientAlertSeen) return false;
            self.PatientAlertSeen = newest;
            return true;
        }

        /// <summary>선택기 patient: 부상 단계가 큰 사람 → 가까운 사람 → ID 순.</summary>
        public static (Character target, float injury) SelectPatient(World world, GameData data, Character self)
        {
            Character best = null;
            float bestDist = float.MaxValue;
            foreach (var t in world.Characters.Present()) // ID 순
            {
                if (!IsPatient(world, data, self, t)) continue;
                float d = Distance(self, t);
                if (best != null && (t.Injury < best.Injury || (t.Injury == best.Injury && d >= bestDist))) continue;
                best = t;
                bestDist = d;
            }
            return (best, best == null ? 0f : InjuryInput(best.Injury));
        }

        /// <summary>치료 시간 (03 3.9): 기본 시간 × (timeBase − 치료 기술 × timePerSkill), 최소 timeMin배.</summary>
        public static int Minutes(GameData data, Character healer, Character patient, bool herb = false)
        {
            var b = data.Balance.Treatment;
            if (!b.TreatMinutes.TryGetValue(patient.Injury.ToString(), out var baseMinutes)) return 0;
            int skill = healer.Skill(b.Skill)?.Level ?? 0;
            float factor = Math.Max(b.TimeMin, b.TimeBase - skill * b.TimePerSkill);
            int minutes = Math.Max(1, (int)Math.Round(baseMinutes * factor));
            return herb && data.Economy.TimberSearch?.Herbs is HerbSearchDef herbs
                ? Math.Max(1, (int)Math.Ceiling(minutes * herbs.TreatmentFactor)) : minutes;
        }

        internal static bool TryUseHerb(World world, GameData data, Character healer, Character patient)
        {
            string place = data.Balance.Treatment.Place;
            return WaitingAtPlace(data, patient) && world.Map?.Facilities.IsOperating(place) == true &&
                !world.DamagedFacilities.Contains(place) && world.Timber?.UseHerb(world, healer, patient) == true;
        }

        /// <summary>치료된 중상의 고비 사망 확률 (03 3.9): max(최소, 기본 − 치료 기술 × 기술당).</summary>
        public static float ComplicationChance(TreatmentBalance b, int skill) =>
            Math.Max(b.SevereTreatedDeathMin, b.SevereTreatedDeathBase - skill * b.SevereTreatedDeathPerSkill);

        /// <summary>치료를 마쳤다: 사실을 남기고 부상 경과를 바꾼다. 의무실에서 기다리던 환자는 그 행동을 끝낸다.</summary>
        public static LogEntry Apply(World world, GameData data, Character healer, Character patient)
        {
            var b = data.Balance.Treatment;
            var aftermath = data.Balance.Battle.Aftermath;
            long now = world.Clock.Tick;
            var causes = patient.InjuryFact.IsValid ? new[] { new CauseCandidate(patient.InjuryFact, CauseKind.Trigger, 1f) } : null;
            var fact = world.Log.Record(now, LogType.StateChange, "Treated", 3, new[] { healer.Id, patient.Id }, causes,
                textKey: "log.injury.TreatedBy", textArgs: new[] { healer.Name, patient.Name });
            patient.InjuryTreated = true;
            patient.TreatedFact = fact.Id;
            if (patient.Injury == InjuryLevel.Light)
                patient.InjuryUntil = Math.Min(patient.InjuryUntil, now + (long)b.LightTreatedDays * SimClock.MinutesPerDay);
            else
            {
                if (patient.Injury == InjuryLevel.Dying)
                {
                    patient.DownWitnesses.Clear(); // 살아났다
                    Combat.PermanentInjury.Roll(world, data, patient, b.PermanentDyingSurvived, patient.InjuryFact); // 빈사에서 살아남 (03 3.9)
                }
                patient.Injury = InjuryLevel.Severe;
                patient.InjuryUntil = now + (long)aftermath.SevereDays * SimClock.MinutesPerDay;
                patient.InjuryCheckAt = now + (long)(b.ComplicationHours * SimClock.MinutesPerHour);
                patient.TreatedSkill = healer.Skill(b.Skill)?.Level ?? 0;
                patient.ComplicationPending = true;
            }
            if (WaitingAtPlace(data, patient)) { patient.Action.Completed = true; patient.Activity = Activity.Idle; }
            return fact;
        }

        static float Distance(Character a, Character b)
        {
            int dx = a.Position.X - b.Position.X, dy = a.Position.Y - b.Position.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
