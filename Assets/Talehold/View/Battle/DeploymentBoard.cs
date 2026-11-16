using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;

namespace Talehold.View.Battle
{
    /// <summary>배치 화면의 주민 칩.</summary>
    public sealed class DeployChip
    {
        public CharacterId Id;
        public string Name;
        public bool Leader, Injured, ZoneOnly;
    }

    /// <summary>배치 화면의 구역 카드.</summary>
    public sealed class ZoneCard
    {
        public string Id, Name, Engagement;
        public int Slots;
        public List<DeployChip> Members = new List<DeployChip>();
    }

    /// <summary>
    /// 배치 화면 1차의 모델 (07 7.9 W6 배치 화면 1차). 순수 C#이고 Sim 상태는 읽기만 한다.
    /// 고치는 함수는 새 계획을 돌려준다(원래 계획은 그대로).
    /// </summary>
    public static class DeploymentBoard
    {
        /// <summary>배치할 수 있는 주민: 성 안·성 밖(Sim 검증과 같다), ID 순.</summary>
        public static IEnumerable<Character> Residents(World world) =>
            world.Characters.All.Where(c => c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away).OrderBy(c => c.Id.Value);

        /// <summary>처음 계획: 저장한 계획, 없으면 기본 계획의 복사본.</summary>
        public static DeploymentPlan Start(World world, GameData data) => Copy(world.Deployment ?? DeploymentSystem.DefaultPlan(world, data));

        public static DeploymentPlan Copy(DeploymentPlan plan)
        {
            var copy = new DeploymentPlan();
            foreach (var e in plan.Entries) copy.Add(e.Resident, e.Zone, e.Slot);
            foreach (var kv in plan.Leaders) copy.Leaders[kv.Key] = kv.Value;
            foreach (var kv in plan.Engagements) copy.Engagements[kv.Key] = kv.Value;
            return copy;
        }

        /// <summary>계획에서 빼고 분대장 지정도 지운다.</summary>
        public static DeploymentPlan Evacuate(DeploymentPlan plan, CharacterId who)
        {
            var copy = Copy(plan);
            copy.Entries.RemoveAll(e => e.Resident == who);
            foreach (var zone in copy.Leaders.Where(kv => kv.Value == who).Select(kv => kv.Key).ToList()) copy.Leaders.Remove(zone);
            return copy;
        }

        /// <summary>구역으로 옮긴다: 빈 슬롯 중 가장 작은 번호, 없으면 슬롯 없이(−1). 다른 구역 분대장이었으면 지정을 지운다.</summary>
        public static DeploymentPlan Move(World world, DeploymentPlan plan, CharacterId who, string zoneId)
        {
            var zone = world.Map.Def.Zones.Find(z => z.Id == zoneId);
            if (zone == null) return plan;
            var current = plan.Of(who);
            if (current.HasValue && current.Value.Zone == zoneId) return plan; // 이미 그 구역
            var copy = Evacuate(plan, who);
            var taken = new HashSet<int>(copy.Entries.Where(e => e.Zone == zoneId && e.Slot >= 0).Select(e => e.Slot));
            int slot = -1;
            for (int i = 0; i < zone.Slots.Count; i++)
                if (!taken.Contains(i)) { slot = i; break; }
            copy.Add(who, zoneId, slot);
            return copy;
        }

        /// <summary>분대장 지정: 그 구역에 있는 주민만.</summary>
        public static DeploymentPlan SetLeader(DeploymentPlan plan, string zoneId, CharacterId who)
        {
            var entry = plan.Of(who);
            if (!entry.HasValue || entry.Value.Zone != zoneId) return plan;
            var copy = Copy(plan);
            copy.Leaders[zoneId] = who;
            return copy;
        }

        public static DeploymentPlan SetEngagement(DeploymentPlan plan, string zoneId, string engagement)
        {
            var copy = Copy(plan);
            copy.Engagements[zoneId] = engagement;
            return copy;
        }

        static DeployChip Chip(Character c, DeploymentPlan plan)
        {
            var entry = plan.Of(c.Id);
            return new DeployChip
            {
                Id = c.Id,
                Name = c.Name,
                Leader = entry.HasValue && plan.Leaders.TryGetValue(entry.Value.Zone, out var leader) && leader == c.Id,
                Injured = c.Injury >= InjuryLevel.Severe,
                ZoneOnly = entry.HasValue && entry.Value.Slot < 0,
            };
        }

        /// <summary>구역 카드: 맵 데이터 순서. 주민은 슬롯 순(구역만 받은 주민은 뒤, ID 순).</summary>
        public static List<ZoneCard> Zones(World world, GameData data, DeploymentPlan plan)
        {
            var s = data.Strings;
            var residents = Residents(world).ToDictionary(c => c.Id);
            return world.Map.Def.Zones.Select(z => new ZoneCard
            {
                Id = z.Id,
                Name = s.Get("place." + z.Id),
                Slots = z.Slots.Count,
                Engagement = plan.Engagements.TryGetValue(z.Id, out var e) ? e : data.Balance.Battle.Orders.DefaultEngagement,
                Members = plan.Entries.Where(en => en.Zone == z.Id && residents.ContainsKey(en.Resident))
                    .OrderBy(en => en.Slot < 0 ? int.MaxValue : en.Slot).ThenBy(en => en.Resident.Value)
                    .Select(en => Chip(residents[en.Resident], plan)).ToList(),
            }).ToList();
        }

        /// <summary>대피(계획에 없는) 주민, ID 순.</summary>
        public static List<DeployChip> Evacuees(World world, DeploymentPlan plan) =>
            Residents(world).Where(c => !plan.Of(c.Id).HasValue).Select(c => Chip(c, plan)).ToList();

        /// <summary>판을 다시 지을지 정하는 열쇠: 계획 내용(줄·분대장·방침).</summary>
        public static string Signature(DeploymentPlan plan) =>
            string.Join(",", plan.Entries.OrderBy(e => e.Resident.Value).Select(e => e.Resident.Value + "@" + e.Zone + ":" + e.Slot))
            + "|" + string.Join(",", plan.Leaders.Select(kv => kv.Key + "=" + kv.Value.Value))
            + "|" + string.Join(",", plan.Engagements.Select(kv => kv.Key + "=" + kv.Value));
    }
}
