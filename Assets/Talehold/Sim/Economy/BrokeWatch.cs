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
    /// 빈털터리 (13.11 Broke): 배고픈데 먹을 방법(13.7 방법 1~3)이 하나도 없는 주민을 정시마다 찾는다.
    /// 2026-11-30(17.14): 상태가 아니라 변화를 알린다. 시작할 때 `Broke` 한 번, 이어지면 escalateDays마다 `BrokeOngoing`("N일째"),
    /// 먹을 방법이 endHours 동안 이어지면 `BrokeEnded`. 먹을 수 없으면 식사 후보가 아니어서(13.12) 굶음 횟수에도 잡히지 않으니,
    /// 이 사실이 성주에게 "왜 굶는지"를 보여 준다(P1). 원인 = 밀린 급여 사실 → 없으면 지금 직무의 배치 Command. 이어짐·끝의 원인 = 시작 사실.
    /// </summary>
    public sealed class BrokeWatch : ITickSystem
    {
        public const string Kind = "Broke";
        public const string Ongoing = "BrokeOngoing";
        public const string Ended = "BrokeEnded";
        readonly BrokeDef _def;

        readonly GameData _data;
        public BrokeWatch(GameData data) { _data = data; _def = data.Economy.Broke; }

        public static void Register(World world, GameData data) => world.Pipeline.Register(TickStage.Hourly, new BrokeWatch(data));

        public void Tick(World world)
        {
            if (world.Clock.Minute != 0 || world.Economy == null || world.Run.Phase != RunPhase.Life) return;
            long now = world.Clock.Tick;
            foreach (var c in world.Characters.All) // ID 순
            {
                JobAssignment.ReviewRequest(world, _data, c);
                if (c.Status != CharacterStatus.Active) continue;
                bool canEat = world.Economy.CanEat(world, c);
                bool hungry = c.Need(NeedIds.Hunger) < _def.HungerBelow;
                if (c.BrokeOnset.IsValid)
                {
                    var onset = new[] { new CauseCandidate(c.BrokeOnset, CauseKind.Trigger, 1f) };
                    if (canEat)
                    {
                        if (c.BrokeRecoveredTick < 0) c.BrokeRecoveredTick = now;
                        if (now - c.BrokeRecoveredTick < (long)(_def.EndHours * SimClock.MinutesPerHour)) continue;
                        world.Log.Record(now, LogType.Threshold, Ended, _def.EndImportance, new[] { c.Id }, onset,
                            textKey: "log.economy.BrokeEnded", textArgs: new[] { c.Name });
                        c.BrokeOnset = default;
                        c.BrokeSinceTick = c.BrokeNoticeTick = c.BrokeRecoveredTick = -1;
                        continue;
                    }
                    c.BrokeRecoveredTick = -1;
                    if (!hungry || now - c.BrokeNoticeTick < (long)(_def.EscalateDays * SimClock.MinutesPerDay)) continue;
                    int days = (int)((now - c.BrokeSinceTick) / SimClock.MinutesPerDay);
                    world.Log.Record(now, LogType.Threshold, Ongoing, _def.Importance, new[] { c.Id }, onset,
                        textKey: "log.economy.BrokeOngoing", textArgs: new[] { c.Name, days.ToString() });
                    c.BrokeNoticeTick = now;
                    continue;
                }
                if (!hungry || canEat) continue;
                var causes = new List<CauseCandidate>();
                var arrears = world.Economy.Arrears.FirstOrDefault(a => a.Who == c.Id);
                if (arrears != null && arrears.StartFact.IsValid) causes.Add(new CauseCandidate(arrears.StartFact, CauseKind.Condition, 1f));
                else if (c.JobChangeFact.IsValid) causes.Add(new CauseCandidate(c.JobChangeFact, CauseKind.Condition, 1f));
                var fact = world.Log.Record(now, LogType.Threshold, Kind, _def.Importance, new[] { c.Id }, causes,
                    textKey: "log.economy.Broke", textArgs: new[] { c.Name });
                c.BrokeOnset = fact.Id;
                c.BrokeSinceTick = c.BrokeNoticeTick = now;
                c.BrokeRecoveredTick = -1;
            }
        }
    }
}
