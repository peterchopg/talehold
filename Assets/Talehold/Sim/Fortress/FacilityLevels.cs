using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 시설의 지금 레벨 (16.5 구현 규칙 단계 4). 시설 목록 순서 그대로 둔다(결정론).
    /// 레벨은 강화·수요 성장(단계 5·7)에서 바뀐다.
    /// </summary>
    public sealed class FacilityLevels
    {
        public sealed class Entry
        {
            public FacilityDef Def { get; }
            public int Level { get; internal set; }

            internal Entry(FacilityDef def, int level)
            {
                Def = def;
                Level = level;
            }
        }

        readonly List<Entry> _entries = new List<Entry>();
        public IReadOnlyList<Entry> All => _entries;

        public FacilityLevels(IReadOnlyList<FacilityDef> facilities)
        {
            if (facilities == null) return;
            foreach (var f in facilities) _entries.Add(new Entry(f, f.StartLevel));
        }

        public Entry Find(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Def.Id == id) return _entries[i];
            return null;
        }

        /// <summary>
        /// 직무 정원: 작업장이 시설이면 그 시설 지금 레벨의 jobs[직무]. 레벨에 그 직무가 없으면 null(정원 없음),
        /// 시설이 아직 없으면 0. 작업장이 시설이 아니면 null.
        /// </summary>
        public int? JobCapacity(GameData data, string jobId)
        {
            var job = data.Job(jobId);
            var facility = Find(job?.Workplace);
            if (facility == null) return null;
            var level = facility.Def.Level(facility.Level);
            if (level == null) return 0;
            return level.Jobs.TryGetValue(jobId, out var n) ? n : (int?)null;
        }

        /// <summary>그 직무를 맡은 주민 수(활동 중·성 밖). except는 세지 않는다.</summary>
        public static int JobCount(World world, string jobId, CharacterId? except = null)
        {
            int n = 0;
            foreach (var c in world.Characters.Present())
            {
                if (except.HasValue && c.Id == except.Value) continue;
                if ((c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away) && (c.JobId ?? JobKinds.None) == jobId) n++;
            }
            return n;
        }

        /// <summary>이 직무에 한 명 더 넣을 수 있는가.</summary>
        public bool HasRoom(World world, GameData data, string jobId, CharacterId? except = null)
        {
            var cap = JobCapacity(data, jobId);
            return !cap.HasValue || JobCount(world, jobId, except) < cap.Value;
        }
    }
}
