using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    /// <summary>
    /// 빈털터리 (13.11 Broke, 2026-11-24): 배고픈데 먹을 방법(13.7 방법 1~3)이 하나도 없는 주민을 정시마다 찾아
    /// 주민마다 하루 한 번 사실로 남긴다. 먹을 수 없으면 식사 후보가 아니어서(13.12) 굶음 횟수에도 잡히지 않으니,
    /// 이 사실이 성주에게 "왜 굶는지"를 보여 준다(P1). 원인 = 밀린 급여 사실 → 없으면 지금 직무의 배치 Command.
    /// </summary>
    public sealed class BrokeWatch : ITickSystem
    {
        public const string Kind = "Broke";
        readonly BrokeDef _def;

        public BrokeWatch(GameData data) => _def = data.Economy.Broke;

        public static void Register(World world, GameData data) => world.Pipeline.Register(TickStage.Hourly, new BrokeWatch(data));

        public void Tick(World world)
        {
            if (world.Clock.Minute != 0 || world.Economy == null || world.Run.Phase != RunPhase.Life) return;
            int day = world.Clock.Day;
            foreach (var c in world.Characters.All) // ID 순
            {
                if (c.Status != CharacterStatus.Active || c.LastBrokeDay == day) continue;
                if (c.Need(NeedIds.Hunger) >= _def.HungerBelow || world.Economy.CanEat(world, c)) continue;
                c.LastBrokeDay = day;
                var causes = new List<CauseCandidate>();
                var arrears = world.Economy.Arrears.FirstOrDefault(a => a.Who == c.Id);
                if (arrears != null && arrears.StartFact.IsValid) causes.Add(new CauseCandidate(arrears.StartFact, CauseKind.Condition, 1f));
                else if (c.JobChangeFact.IsValid) causes.Add(new CauseCandidate(c.JobChangeFact, CauseKind.Condition, 1f));
                world.Log.Record(world.Clock.Tick, LogType.Threshold, Kind, _def.Importance, new[] { c.Id }, causes,
                    textKey: "log.economy.Broke", textArgs: new[] { c.Name });
            }
        }
    }
}
