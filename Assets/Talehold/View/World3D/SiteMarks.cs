using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using UnityEngine;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 맵 위 공사 표시 (16.11 구현 규칙 단계 9c): 공사 칸 비계, 현장의 자재 더미·손수레, 빈 부지의 말뚝 표지판.
    /// 순수 계산이고 Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class SiteMarks
    {
        public List<SimTile> Scaffold { get; } = new List<SimTile>();
        /// <summary>(칸, 소품 그림 이름).</summary>
        public List<(SimTile tile, string prop)> Props { get; } = new List<(SimTile, string)>();
        /// <summary>이미 열린 야외 시설의 부지 바닥 그림. Sim의 길 찾기에는 영향이 없다.</summary>
        public List<(SimTile tile, string sprite)> Floors { get; } = new List<(SimTile, string)>();

        public static SiteMarks From(World world, World3dPixel2dConstruction look,
            IReadOnlyDictionary<string, World3dPixel2dSiteFloor> siteFloors = null)
        {
            var marks = new SiteMarks();
            var map = world?.Map;
            if (map == null || look == null) return marks;
            if (siteFloors != null)
                foreach (var e in map.Facilities.All)
                {
                    if (e.Level < 1 || e.Def.Level(e.Level)?.Building != null ||
                        !siteFloors.TryGetValue(e.Def.Id, out var floor) || string.IsNullOrEmpty(floor?.Sprite)) continue;
                    var p = e.Def.Plot;
                    if (p == null || p.Length != 4) continue;
                    int inset = Mathf.Max(0, floor.Inset);
                    for (int y = p[1] + inset; y < p[1] + p[3] - inset; y++)
                        for (int x = p[0] + inset; x < p[0] + p[2] - inset; x++)
                        {
                            var t = new SimTile(x, y);
                            if (map.Def.Grid.IsWalkable(t)) marks.Floors.Add((t, floor.Sprite));
                        }
                }
            marks.Scaffold.AddRange(map.ConstructionTiles);
            // 현장: 현장 칸 가운데 부지에서 가장 먼 칸들(인부가 서는 가까운 칸을 피한다)
            foreach (var site in map.Facilities.Queue)
            {
                var spots = ConstructionSite.Spots(map, site);
                if (site.IsMove)
                {
                    var target = ConstructionSite.TargetRect(site, map.Facilities.Find(site.Def.Id));
                    AddMarker(Closest(spots, site.SourceRect), look.Pile);
                    AddMarker(Closest(spots, target), look.Barrow);
                    continue;
                }
                if (spots.Count > 0 && !string.IsNullOrEmpty(look.Pile)) marks.Props.Add((spots[spots.Count - 1], look.Pile));
                if (spots.Count > 1 && !string.IsNullOrEmpty(look.Barrow)) marks.Props.Add((spots[spots.Count - 2], look.Barrow));
            }
            // 빈 부지(레벨 0, 공사 줄에 없음): 부지 가운데에 말뚝 표지판
            if (!string.IsNullOrEmpty(look.Sign))
            {
                // 자유 배치된 야외 시설은 Buildings에 없으므로 실제 시설·공사 모양도 본다.
                var occupied = new HashSet<SimTile>();
                foreach (var e in map.Facilities.All)
                    if (e.Level > 0)
                        occupied.UnionWith(ConstructionSite.Tiles(MapComposer.ShiftRect(ConstructionSite.ShapeRect(e.Def, e.Level), e.Offset)));
                foreach (var site in map.Facilities.Queue)
                    occupied.UnionWith(ConstructionSite.Tiles(ConstructionSite.TargetRect(site, map.Facilities.Find(site.Def.Id))));

                foreach (var e in map.Facilities.All)
                {
                    var p = e.Def.Plot;
                    if (e.Level >= 1 || map.Facilities.Pending(e.Def.Id) != null || p == null || p.Length != 4) continue;
                    var center = new SimTile(p[0] + p[2] / 2, p[1] + p[3] / 2);
                    if (!occupied.Contains(center) && map.Grid.IsWalkable(center) && !map.Def.Buildings.Any(b => b.Contains(center)))
                        marks.Props.Add((center, look.Sign));
                }
            }
            return marks;

            void AddMarker(SimTile? t, string sprite)
            {
                if (t.HasValue && !string.IsNullOrEmpty(sprite)) marks.Props.Add((t.Value, sprite));
            }
        }

        static SimTile? Closest(List<SimTile> spots, int[] r)
        {
            return spots.OrderBy(t => Mathf.Abs(t.X - r[0] - r[2] / 2) + Mathf.Abs(t.Y - r[1] - r[3] / 2))
                .Select(t => (SimTile?)t).FirstOrDefault();
        }

        /// <summary>레벨이 바뀐 시설의 먼지 칸: 지금 레벨 건물(없으면 부지)의 테두리 칸을 한 칸 건너 하나씩.</summary>
        public static List<SimTile> DustTiles(FacilityDef def, int level, SimTile offset = default)
        {
            var result = new List<SimTile>();
            var b = def.Level(level)?.Building;
            int[] r = MapComposer.ShiftRect(b != null && b.Valid ? b.Rect : def.Plot, offset);
            if (r == null || r.Length != 4) return result;
            int i = 0;
            for (int y = r[1]; y < r[1] + r[3]; y++)
                for (int x = r[0]; x < r[0] + r[2]; x++)
                {
                    bool edge = x == r[0] || y == r[1] || x == r[0] + r[2] - 1 || y == r[1] + r[3] - 1;
                    if (edge && i++ % 2 == 0) result.Add(new SimTile(x, y));
                }
            return result;
        }
    }

    /// <summary>먼지 한 덩이: 조금 떠오르며 흐려지다 사라진다 (16.11 커지는 순간).</summary>
    public sealed class DustPuff : MonoBehaviour
    {
        public float Seconds = 1.2f;
        float _t;
        SpriteRenderer _sr;
        Vector3 _start;

        void Start()
        {
            _sr = GetComponent<SpriteRenderer>();
            _start = transform.position;
        }

        void Update()
        {
            _t += Time.deltaTime;
            float k = Mathf.Clamp01(_t / Mathf.Max(0.01f, Seconds));
            transform.position = _start + new Vector3(0f, 0.4f * k, 0f);
            if (_sr != null) _sr.color = new Color(1f, 1f, 1f, 1f - k);
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
