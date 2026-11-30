using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.View.Front
{
    /// <summary>
    /// 부임 장면의 장면 목록 (22.7). 순수 C#: 세계를 읽기만 한다. 연출(카메라·띠)은 PrologueDirector.
    /// </summary>
    public static class PrologueModel
    {
        public enum ShotKind { Arrive, Greet, Pair, Resident }

        public sealed class Shot
        {
            public ShotKind Kind;
            /// <summary>비출 사람. 부임은 없음, 인사·소개는 한 명, 쌍은 두 명.</summary>
            public List<CharacterId> Actors = new List<CharacterId>();
            public string Caption;
            public float Seconds;
        }

        /// <summary>장면 목록. 첫 판이 아니면 부임·인사만 (22.7).</summary>
        public static List<Shot> Shots(World world, GameData data, bool firstRun)
        {
            var s = data.Strings;
            var b = data.Balance.Front;
            string lord = string.IsNullOrEmpty(world.Setup?.LordName) ? RunSetupModel.DefaultLordName(data) : world.Setup.LordName;
            var shots = new List<Shot>
            {
                new Shot { Kind = ShotKind.Arrive, Caption = s.Get("front.prologue.arrive", lord), Seconds = b.PrologueArriveSeconds },
            };

            var greeter = Representative(world);
            if (greeter != null)
                shots.Add(new Shot { Kind = ShotKind.Greet, Actors = { greeter.Id }, Caption = s.Get("front.prologue.greet", greeter.Name), Seconds = b.PrologueGreetSeconds });
            if (!firstRun) return shots;

            var introduced = new HashSet<CharacterId>();
            foreach (var p in RunSetupModel.StartingPairs(world))
            {
                var a = world.Characters.Get(p.A);
                var c = world.Characters.Get(p.B);
                if (a == null || c == null) continue;
                shots.Add(new Shot { Kind = ShotKind.Pair, Actors = { a.Id, c.Id }, Caption = s.Get(p.TextKey, a.Name, c.Name), Seconds = b.ProloguePairSeconds });
                introduced.Add(a.Id);
                introduced.Add(c.Id);
            }
            foreach (var c in world.Characters.All.Where(c => !introduced.Contains(c.Id)).OrderBy(c => c.Id.Value))
                shots.Add(new Shot { Kind = ShotKind.Resident, Actors = { c.Id }, Caption = ResidentLine(c, data), Seconds = b.PrologueResidentSeconds });
            return shots;
        }

        /// <summary>대표: 충성이 가장 높은 사람, 같으면 ID가 작은 사람 (lord_arrival 역할 우선과 같은 기준).</summary>
        public static Character Representative(World world) =>
            world.Characters.All.Where(c => c.Status == CharacterStatus.Active)
                .OrderByDescending(c => c.Loyalty).ThenBy(c => c.Id.Value).FirstOrDefault();

        /// <summary>"이름 · 직무 · 핵심 특성" (데이터 이름).</summary>
        public static string ResidentLine(Character c, GameData data)
        {
            var s = data.Strings;
            string job = c.JobId == null ? s.Get("info.no_job") : data.Job(c.JobId)?.Name ?? c.JobId;
            string trait = c.CoreTrait == null ? "" : data.Traits.Find(t => t.Id == c.CoreTrait)?.Name ?? c.CoreTrait;
            return s.Get("front.prologue.resident", c.Name, job, trait);
        }

        public static float TotalSeconds(IEnumerable<Shot> shots) => shots.Sum(x => x.Seconds);
    }
}
