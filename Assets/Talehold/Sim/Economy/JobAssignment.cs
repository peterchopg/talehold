using System;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    /// <summary>직무 배치 (07 7.11 AssignJob, 13.4).</summary>
    public sealed class AssignJobCommand : Command
    {
        public CharacterId Character { get; }
        public string Job { get; }

        public AssignJobCommand(CharacterId character, string job)
        {
            Character = character;
            Job = job;
        }
    }

    /// <summary>
    /// 직무 배치 처리 (13.4, 13.14 2차): 명령 사실이 원인. 작업장으로 가는 행동 중이면 끝내 다시 고르게 한다.
    /// 바꾼 뒤 적응 시간 동안 생산이 줄고, 짧은 기간에 다시 바꾸면 기분 요인(출처 = 이번 명령 사실).
    /// 시설 정원(16.5 단계 4)을 넘으면 거절한다. 사건 효과(Change 직접 호출)는 정원을 보지 않는다.
    /// </summary>
    public static class JobAssignment
    {
        internal static void ReviewRequest(World w, GameData data, Character c)
        {
            var econ = w.Economy;
            JobDef wanted = null;
            bool food = false;
            var sites = w.Map?.Facilities;
            bool hungry = c.Need(NeedIds.Hunger) < data.Economy.Broke.HungerBelow;
            if (c.Status == CharacterStatus.Active && sites != null &&
                (c.Wallet.Balance < econ.Price(w, ItemIds.Meal) || (hungry && !econ.CanEat(w, c))))
            {
                int wage = data.Job(c.JobId ?? JobKinds.None)?.Wage ?? 0;
                int payroll = w.Characters.All.Where(p => p.Status == CharacterStatus.Active || p.Status == CharacterStatus.Away)
                    .Sum(p => data.Job(p.JobId ?? JobKinds.None)?.Wage ?? 0);
                int available = econ.Treasury.Balance - econ.Arrears.Sum(a => a.Amount) - payroll + wage;
                bool ProvidesFood(JobDef j) => (j.Output?.Item == ItemIds.Food && w.Farm?.Plots.Count > 0)
                    || (j.SearchesTimber && w.Outdoor?.HasFruitInWorkArea(w) == true);
                var choices = data.Jobs.Where(j => j.Kind != JobKinds.None && sites.HasWorkplace(data, j.Id)
                    && (j.Id == c.JobId || sites.HasRoom(w, data, j.Id, c.Id))).ToList();
                bool Paid(JobDef j) => j.Wage > 0 && j.Wage <= available;
                food = (hungry || !choices.Any(Paid)) && choices.Any(ProvidesFood);
                var suitable = choices.Where(j => food ? ProvidesFood(j) : Paid(j));
                // An already viable livelihood takes precedence over switching for marginal gains.
                if (!suitable.Any(j => j.Id == c.JobId))
                    wanted = suitable.OrderByDescending(j => j.Skill == null ? 0 : c.Skill(j.Skill)?.Level ?? 0)
                        .ThenByDescending(j => j.Skill == null ? 0 : (int)(c.Skill(j.Skill)?.Interest ?? InterestLevel.None))
                        .ThenByDescending(j => j.Wage).FirstOrDefault();
            }
            bool wantsFood = wanted != null && food;
            if (c.RequestedJob == wanted?.Id && c.RequestsFoodAccess == wantsFood) return;
            c.RequestedJob = wanted?.Id;
            c.RequestsFoodAccess = wantsFood;
            if (wanted != null)
                w.Log.Record(w.Clock.Tick, Talehold.Sim.Log.LogType.Economy, "JobRequested", data.Economy.Broke.EndImportance,
                    new[] { c.Id }, textKey: food ? "jobs.request.food" : "jobs.request.pay",
                    textArgs: new[] { c.Name, wanted.Name });
        }

        public static void RegisterCommands(World world, GameData data)
        {
            world.Commands.Register<AssignJobCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life && w.Run.Phase != RunPhase.Muster) return CommandResult.Reject("err.wrong_phase");
                var c = w.Characters.Get(cmd.Character);
                if (c == null || (c.Status != CharacterStatus.Active && c.Status != CharacterStatus.Away)) return CommandResult.Reject("err.no_character");
                if (data.Job(cmd.Job ?? "") == null) return CommandResult.Reject("err.unknown_job");
                if ((c.JobId ?? JobKinds.None) == cmd.Job) return CommandResult.Reject("err.same_job");
                if (w.Map?.Facilities != null && !w.Map.Facilities.HasWorkplace(data, cmd.Job)) return CommandResult.Reject("err.no_workplace"); // 일터가 아직 없음 (13.4 직무 = 일터, 23.6)
                if (w.Map?.Facilities != null && !w.Map.Facilities.HasRoom(w, data, cmd.Job, c.Id)) return CommandResult.Reject("err.job_full"); // 시설 정원 (16.5 단계 4)

                Change(w, data, c, cmd.Job, w.CommandFact(cmd));
                return CommandResult.Ok();
            });
        }

        /// <summary>
        /// 시작 직무 (02 2.5, 2026-12-01): 원형의 기본 직무의 일터가 시작 시설에 없으면 기본 일(jobs.json basic, 목록 순) 가운데
        /// 그 사람의 주 기술 레벨이 가장 높은 일로 바꾼다. 같으면 목록 앞쪽. 런 시작 상태라 사실·기분이 없다.
        /// </summary>
        public static void FallBackStartJobs(World w, GameData data)
        {
            var facilities = w.Map?.Facilities;
            if (facilities == null) return;
            var basic = data.Jobs.Where(j => j.Basic && facilities.HasWorkplace(data, j.Id)).ToList();
            if (basic.Count == 0) return;
            foreach (var c in w.Characters.All.OrderBy(c => c.Id.Value))
            {
                if (c.JobId == null || facilities.HasWorkplace(data, c.JobId)) continue;
                JobDef best = null; int bestLevel = -1;
                foreach (var j in basic)
                {
                    int level = j.Skill == null ? 0 : c.Skill(j.Skill)?.Level ?? 0;
                    if (level > bestLevel) { best = j; bestLevel = level; }
                }
                c.JobId = best.Id;
            }
        }

        /// <summary>직무를 바꾼다 (13.4): 잦은 변경 기분 요인, 진행도 초기화, 작업장 행동 끝냄. 명령·사건 효과가 함께 쓴다.</summary>
        public static void Change(World w, GameData data, Character c, string job, EntryId cause)
        {
            var jc = data.Economy.JobChange;
            var churn = data.MoodFactors.FirstOrDefault(m => m.Id == jc.ChurnMoodFactor);
            long now = w.Clock.Tick;
            if (churn != null && c.JobChangedTick >= 0 && now - c.JobChangedTick < (long)jc.ChurnDays * SimClock.MinutesPerDay)
                c.MoodFactors.Add(churn, now, 1f, 0, cause);

            // 직전 직무와 그 기간 (04 4.9 직무 불만 "잘하던 일에서 떼임"). 런 시작 직무는 0틱부터 센다.
            c.PreviousJobId = c.JobId;
            c.PreviousJobDays = (int)((now - Math.Max(0L, c.JobChangedTick)) / SimClock.MinutesPerDay);
            c.JobChangeFact = cause;
            c.JobId = job;
            c.RequestedJob = null;
            c.RequestsFoodAccess = false;
            c.JobChangedTick = now;
            c.ProductionProgress = 0f; // 이전 직무의 진행도는 새 직무 산출이 아니다

            // 이전 작업장으로 가거나 일하는 중이면 끝내 다음 결정 때 새 직무로 고르게 한다.
            var a = c.Action;
            if (a != null && !a.Completed && a.Def.Exec?.Place == ExecPlaces.Workplace)
            {
                a.Completed = true;
                c.Activity = Activity.Idle;
                c.Move.Clear();
            }
        }
    }
}
