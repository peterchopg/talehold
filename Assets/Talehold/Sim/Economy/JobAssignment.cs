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
        public static void RegisterCommands(World world, GameData data)
        {
            world.Commands.Register<AssignJobCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life && w.Run.Phase != RunPhase.Muster) return CommandResult.Reject("err.wrong_phase");
                var c = w.Characters.Get(cmd.Character);
                if (c == null || (c.Status != CharacterStatus.Active && c.Status != CharacterStatus.Away)) return CommandResult.Reject("err.no_character");
                if (data.Job(cmd.Job ?? "") == null) return CommandResult.Reject("err.unknown_job");
                if ((c.JobId ?? JobKinds.None) == cmd.Job) return CommandResult.Reject("err.same_job");
                if (w.Map?.Facilities != null && !w.Map.Facilities.HasRoom(w, data, cmd.Job, c.Id)) return CommandResult.Reject("err.job_full"); // 시설 정원 (16.5 단계 4)

                Change(w, data, c, cmd.Job, w.CommandFact(cmd));
                return CommandResult.Ok();
            });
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
