using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 무기고의 출전 지급 (16.5 구현 규칙 단계 8d): 전투 시작 때 지어진 시설의 issue를 모아
    /// 주민 ID 순으로 맨손인 유닛에 무기, 방어구가 없는 유닛에 방어구를 각각 count벌까지 준다.
    /// </summary>
    public static class ArmoryIssue
    {
        public static void Apply(World world, GameData data, BattleSim battle)
        {
            var facilities = world.Map?.Facilities;
            if (facilities == null) return;
            var weapons = new List<(WeaponDef def, int left)>();
            var armors = new List<(ArmorDef def, int left)>();
            foreach (var e in facilities.All)
            {
                var issue = facilities.IsOperating(e.Def.Id) ? e.Def.Level(e.Level)?.Issue : null;
                if (issue == null || issue.Count <= 0) continue;
                var w = issue.Weapon != null ? data.Weapons.Weapon(issue.Weapon) : null;
                var a = issue.Armor != null ? data.Weapons.Armor(issue.Armor) : null;
                if (w != null) weapons.Add((w, issue.Count));
                if (a != null) armors.Add((a, issue.Count));
            }
            if (weapons.Count == 0 && armors.Count == 0) return;

            string bare = data.Weapons.DefaultWeapon;
            int gaveWeapons = 0, gaveArmors = 0;
            var receivers = new List<CharacterId>();
            var residents = battle.Units.Where(u => u.Key.Side == BattleSide.Resident && u.Character != null)
                .OrderBy(u => u.Character.Id.Value).ToList();
            foreach (var u in residents)
            {
                bool got = false;
                if (u.Profile.Weapon == null || u.Profile.Weapon.Id == bare)
                    for (int i = 0; i < weapons.Count; i++)
                    {
                        if (weapons[i].left <= 0) continue;
                        u.Profile.Weapon = weapons[i].def;
                        weapons[i] = (weapons[i].def, weapons[i].left - 1);
                        gaveWeapons++; got = true;
                        break;
                    }
                if (u.Profile.Armor == null)
                    for (int i = 0; i < armors.Count; i++)
                    {
                        if (armors[i].left <= 0) continue;
                        u.Profile.Armor = armors[i].def;
                        armors[i] = (armors[i].def, armors[i].left - 1);
                        gaveArmors++; got = true;
                        break;
                    }
                if (got) receivers.Add(u.Character.Id);
            }
            if (receivers.Count == 0) return;
            world.Log.Record(world.Clock.Tick, LogType.Battle, "GearIssued", 2, receivers,
                textKey: "log.facility.GearIssued", textArgs: new[] { gaveWeapons.ToString(), gaveArmors.ToString() });
        }
    }
}
