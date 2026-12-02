using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.View.Jobs
{
    /// <summary>직무 보드 한 줄: 직무, 맡은 주민(ID 순), 고용 직무면 하루 급여 합계.</summary>
    public sealed class JobRow
    {
        public JobDef Job { get; }
        public IReadOnlyList<Character> Members { get; }
        public int DailyWages { get; }
        /// <summary>시설 정원 (16.5 단계 4). 없으면 null.</summary>
        public int? Capacity { get; }
        /// <summary>일터 시설이 아직 지어지지 않았으면 그 시설 ID (13.4 직무 = 일터, 23.10 단계 10). 있으면 null.</summary>
        public string MissingWorkplace { get; }

        public JobRow(JobDef job, IReadOnlyList<Character> members, int dailyWages, int? capacity = null, string missingWorkplace = null)
        {
            Job = job;
            Members = members;
            DailyWages = dailyWages;
            Capacity = capacity;
            MissingWorkplace = missingWorkplace;
        }
    }

    /// <summary>
    /// 화이트박스 직무 보드의 모델 (07 7.5 구현 규칙). 순수 C#이고 Sim 상태는 읽기만 한다.
    /// </summary>
    public static class JobBoardModel
    {
        /// <summary>보드에 나오는 주민: 활동 중이거나 성 밖에 나간 주민.</summary>
        public static IEnumerable<Character> Residents(World world) =>
            world.Characters.Present().OrderBy(c => c.Id.Value);

        /// <summary>jobs.json 순서로, 무직(kind none)은 맨 끝.</summary>
        public static List<JobRow> Rows(World world, GameData data)
        {
            var people = Residents(world).ToList();
            return data.Jobs.OrderBy(j => j.Kind == JobKinds.None ? 1 : 0)
                .Select(j =>
                {
                    var members = people.Where(c => (c.JobId ?? JobKinds.None) == j.Id).ToList();
                    var facilities = world.Map?.Facilities;
                    string missing = facilities != null && !facilities.HasWorkplace(data, j.Id) ? j.Workplace : null;
                    return new JobRow(j, members, j.Kind == JobKinds.Employed ? j.Wage * members.Count : 0, facilities?.JobCapacity(data, j.Id), missing);
                }).ToList();
        }

        /// <summary>
        /// 판을 다시 지을지 정하는 열쇠 (07 7.5 W6 UI 3차): 직무별 인원, 고른 주민, 예약(주민→직무), 안내 줄, 배치 가능 여부.
        /// </summary>
        public static string Signature(IReadOnlyList<JobRow> rows, CharacterId? selected, IEnumerable<(CharacterId who, string job)> pending, string status, bool canAssign)
        {
            var parts = rows.Select(r => r.Job.Id + "=" + string.Join(",", r.Members.Select(c => c.Id.Value)) + "/" + (r.Capacity?.ToString() ?? "-") + (r.MissingWorkplace != null ? "!" : ""));
            var sent = pending.Select(p => p.who.Value + ">" + p.job);
            return string.Join(";", parts) + "|" + (selected?.Value.ToString() ?? "-") + "|" + string.Join(",", sent) + "|" + status + "|" + canAssign;
        }

        /// <summary>
        /// 줄 높이: 줄이 많아 available을 넘으면 넘치지 않게 줄이되 min 아래로는 줄이지 않는다 (07 7.5 W6 UI 3차).
        /// </summary>
        public static float RowHeight(int rows, float available, float preferred, float min)
        {
            if (rows <= 0) return preferred;
            return System.Math.Max(min, System.Math.Min(preferred, available / rows));
        }

        public static string AssignmentBlock(World world, GameData data, CharacterId resident, string job)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return null;
            if (!facilities.HasWorkplace(data, job)) return "err.no_workplace";
            return facilities.HasRoom(world, data, job, resident) ? null : "err.job_full";
        }

        /// <summary>
        /// 고른 주민을 그 직무에 둘 때의 미리보기 1차 (07 7.5 예상 영향): 직무 기술 레벨·관심도, 고용 직무 급여 변화.
        /// 이미 그 직무면 null.
        /// </summary>
        public static string Hint(GameData data, Character c, JobDef job)
        {
            var s = data.Strings;
            if ((c.JobId ?? JobKinds.None) == job.Id) return null;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(job.Skill))
            {
                var skill = c.Skill(job.Skill);
                string name = data.Skills.Find(k => k.Id == job.Skill)?.Name ?? job.Skill;
                string interest = skill == null || skill.Interest == InterestLevel.None ? ""
                    : s.Get(skill.Interest == InterestLevel.Passion ? "jobs.passion" : "jobs.interest");
                parts.Add(s.Get("jobs.hint.skill", name, (skill?.Level ?? 0).ToString(), interest));
            }
            int before = data.Job(c.JobId ?? JobKinds.None)?.Kind == JobKinds.Employed ? data.Job(c.JobId).Wage : 0;
            int after = job.Kind == JobKinds.Employed ? job.Wage : 0;
            if (after != before) parts.Add(s.Get("jobs.hint.wage", (after - before > 0 ? "+" : "−") + System.Math.Abs(after - before)));
            return string.Join(" · ", parts);
        }
    }
}
