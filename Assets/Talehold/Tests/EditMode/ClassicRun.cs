using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;

namespace Talehold.Tests
{
    /// <summary>
    /// 23장 이전의 시작 시설(기본 시설 10개가 처음부터 Lv1)로 런을 만든다. 시작 상태가 아닌 다른 기능을 시험하는 곳에서 쓴다.
    /// 시작 상태 자체는 FacilityStartTests가 본다.
    /// </summary>
    public static class ClassicRun
    {
        public static readonly string[] Facilities = { "farm", "training_ground", "storehouse", "smithy", "infirmary", "tavern" };

        /// <summary>데이터 맵을 복사해 예전 시작 시설로 합친다 (데이터의 맵은 바꾸지 않는다).</summary>
        public static MapDef Map(GameData data, string mapId)
        {
            var map = data.Map(mapId).CloneForRun();
            MapComposer.Compose(map, data.FacilitiesOf(mapId), f => System.Array.IndexOf(Facilities, f.Id) >= 0 ? 1 : f.StartLevel);
            return map;
        }

        public static World Create(GameData data, ulong seed, string mapId, RunPhase initialPhase = RunPhase.Prologue, string campaignId = null, RunOptions options = null)
        {
            options = options ?? new RunOptions();
            options.PrebuiltFacilities = Facilities;
            return NewRun.Create(data, seed, mapId, initialPhase, campaignId, options);
        }
    }
}
