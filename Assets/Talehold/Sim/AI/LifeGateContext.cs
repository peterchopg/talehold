using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;

namespace Talehold.Sim.AI
{
    /// <summary>
    /// 생활 중 행동 gate의 세계 (04 4.13 gate 어휘). 아직 시스템이 없는 값은 "없음"으로 둔다:
    /// 공포 0·부상 없음(전투·부상), 대화·도움·환자·적 수 0(W4 이후), 정책은 기본값.
    /// </summary>
    public sealed class LifeGateContext : IDslContext
    {
        readonly World _world;
        readonly Character _c;
        readonly GameData _data;
        readonly Schedule _schedule;
        readonly Social.InteractionSystem _interactions;

        /// <param name="schedule">schedule.slot을 읽을 때 쓴다. 없으면 기본 일과표.</param>
        /// <param name="interactions">count('talkable')의 대화 가능 판정. 없으면 새로 만든다.</param>
        public LifeGateContext(World world, Character c, GameData data, Schedule schedule = null, Social.InteractionSystem interactions = null)
        {
            _world = world;
            _c = c;
            _data = data;
            _schedule = schedule ?? new Schedule(data.Schedule);
            _interactions = interactions;
        }

        public DslValue Resolve(IReadOnlyList<string> path, List<SourceRef> sources)
        {
            switch (path[0])
            {
                case "self": return Self(path);
                case "policy": return DslValue.Of(""); // 정책 시스템(13.9)이 생기면 선택지
                case "phase": return DslValue.Of(_world.Run.Phase.ToString());
                case "schedule": return DslValue.Of(_schedule.SlotAt(_c, _world.Clock.MinuteOfDay)); // schedule.slot
                default: throw new NotSupportedException($"생활 gate에는 '{string.Join(".", path)}'가 없습니다");
            }
        }

        DslValue Self(IReadOnlyList<string> path)
        {
            if (path.Count == 1) return DslValue.OfEntity(_c.Id.Value);
            switch (path[1])
            {
                case "job": return DslValue.Of(_c.JobId ?? "none");
                case "training": return DslValue.Of(_c.TrainingSkill ?? "");
                case "hasPassion": return DslValue.Of(_c.Skills.Exists(s => s.Interest == InterestLevel.Passion));
                case "need": return DslValue.Of(_c.Need(path[2])); // 욕구는 장부가 없다 (03 3.9)
                case "wallet": return DslValue.Of(_c.Wallet.Balance); // 지갑 (13.12)
                case "stress": return DslValue.Of(_c.Stress); // 장부 출처는 EventLog와 함께
                case "burden": return DslValue.Of(Burden.Value(_c)); // 마음의 짐 (17.2 N1)
                case "grievance": return DslValue.Of(Grievance.Total(Grievance.Items(_world, _c, _data))); // 직무 불만 (04 4.9)
                case "arrears": // 밀린 급여 액수 (13.8)
                {
                    int owed = 0;
                    var list = _world.Economy?.Arrears;
                    if (list != null) foreach (var w in list) if (w.Who == _c.Id) owed += w.Amount;
                    return DslValue.Of(owed);
                }
                case "loyalty": return DslValue.Of(_c.Loyalty);
                case "fear": return DslValue.Of(0);
                case "injury": return DslValue.Of(Treatment.InjuryInput(_c.Injury)); // 04 4.4 (단계 9b)
                case "treated": return DslValue.Of(_c.InjuryTreated);
                case "skill": return DslValue.Of(_c.Skill(path[2])?.Level ?? 0);
                case "zone": return DslValue.Of("");
                case "stallOwner": return DslValue.Of(_world.Economy != null && _world.Economy.Stalls.Vending(_world, _c.Id)); // 13.6 장터
                case "needsInput": return DslValue.Of(Economy.ProductionSystem.NeedsInput(_world, _data, _c)); // 13.6 장보기
                case "abilityReady":
                case "moveOrder":
                    return DslValue.Of(false);
                default: throw new NotSupportedException($"생활 gate에는 'self.{path[1]}'가 없습니다");
            }
        }

        public DslValue Call(string name, IReadOnlyList<DslValue> args, string member, List<SourceRef> sources)
        {
            var map = _world.Map?.Def;
            switch (name)
            {
                case "motive": // 동기 강도 (04 4.15): 종류(·대상)가 맞는 가장 강한 것, 없으면 0
                {
                    var who = _world.Characters.Get(new CharacterId(args[0].Entity)) ?? _c;
                    foreach (var m in who.Motives.Items)
                        if (m.Type == args[1].Text) { sources?.Add(MotiveEffects.SourceOf(who, m)); return DslValue.Of(m.Intensity); }
                    return DslValue.Of(0);
                }
                case "facilityOpen":
                    return DslValue.Of(map != null && map.Workplaces.ContainsKey(args[0].Text) && Built(args[0].Text) && !_world.DamagedFacilities.Contains(args[0].Text));
                case "jobHauls":
                    return DslValue.Of(_data.Job(args[0].Text)?.Hauls == true);
                case "workplaceOpen":
                    var job = _data.Job(args[0].Text);
                    return DslValue.Of(map != null && job?.Workplace != null && map.Workplaces.ContainsKey(job.Workplace) && Built(job.Workplace)
                                       && !_world.DamagedFacilities.Contains(job.Workplace)); // 파손 (06 6.10)
                case "canEat":
                    // 13.7 방법 1~3 중 하나라도 지금 가능 (13.12). 경제가 없는 시스템 테스트에서는 참.
                    return DslValue.Of(_world.Economy == null || _world.Economy.CanEat(_world, _c));
                case "price":
                    // 경제가 없으면(시스템 테스트) 0. 재화가 아닌 값(gift 등)은 기본가.
                    var econ = _world.Economy;
                    if (econ == null) return DslValue.Of(0);
                    return DslValue.Of(econ.Def.Prices.ContainsKey(args[0].Text) ? econ.Price(_world, args[0].Text) : 0);
                case "count":
                    return DslValue.Of(Count(args[0].Text, args.Count > 1 ? args[1].Number : 0));
                default:
                    throw new NotSupportedException($"생활 gate에는 함수 '{name}'가 없습니다");
            }
        }

        /// <summary>장소가 시설이면 지금 레벨이 1 이상이어야 연다 (16.5 단계 8: 아직 짓지 않은 optional 시설).</summary>
        bool Built(string place) => (_world.Map?.Facilities?.Find(place)?.Level ?? 1) >= 1;

        int Count(string filter, double radius)
        {
            if (filter == "talkable")
            {
                var interactions = _interactions ?? new Social.InteractionSystem(_data);
                return _world.Characters.Present().Count(o => o.Id != _c.Id && interactions.IsTalkable(_world, o));
            }
            if (filter == DslVocabularyFilters.NeedsHelp) return TargetSelection.HelpCount(_world, _c, _data.Balance.Ai.Targets); // 04 4.6 단계 9a
            if (filter == DslVocabularyFilters.Patients) return Treatment.PatientCount(_world, _data, _c); // 04 단계 9b
            if (filter == DslVocabularyFilters.Healers) return Treatment.HealerCount(_world, _data, _c);
            if (filter != DslVocabularyFilters.ResidentsNear) return 0; // 적(전투)
            int n = 0;
            foreach (var other in _world.Characters.Present())
            {
                if (other.Id == _c.Id || other.Status != CharacterStatus.Active) continue;
                int dx = other.Position.X - _c.Position.X, dy = other.Position.Y - _c.Position.Y;
                if (dx * dx + dy * dy <= radius * radius) n++;
            }
            return n;
        }
    }

    /// <summary>count 필터 이름 중 생활에서 실제로 세는 것.</summary>
    static class DslVocabularyFilters
    {
        public const string ResidentsNear = "residentsNear";
        public const string NeedsHelp = "needsHelp";
        public const string Patients = "patients";
        public const string Healers = "healers";
    }
}
