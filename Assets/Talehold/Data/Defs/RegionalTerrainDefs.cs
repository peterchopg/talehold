using System;
using System.Collections.Generic;
using System.Linq;

namespace Talehold.Data
{
    public sealed class RegionalTerrainSiteDef
    {
        public string Id { get; set; }
        public int[] Access { get; set; }
        public string ResourceKind { get; set; }
        public string ResourceFeature { get; set; }
        public List<int[]> Resources { get; set; } = new List<int[]>();
    }

    public sealed class RegionalTerrainLayerDef
    {
        public string Kind { get; set; }
        public bool Walkable { get; set; }
        public float Height { get; set; }
        public List<int[]> Rectangles { get; set; } = new List<int[]>();
    }

    public sealed class RegionalTerrainFeatureDef
    {
        public string Kind { get; set; }
        public bool Walkable { get; set; }
        public float Height { get; set; }
        public List<int[]> Tiles { get; set; } = new List<int[]>();
    }

    /// <summary>저장하는 확정 지형. 생성 후보가 바뀌어도 이미 시작한 런의 좌표는 그대로 사용한다 (19.5).</summary>
    public sealed class RegionalTerrainLayoutDef
    {
        public const int CurrentVersion = 1;
        public int Version { get; set; }
        public string Id { get; set; }
        public string Variant { get; set; }
        public int[] Size { get; set; }
        public string Walkable { get; set; }
        public int TrailClearRadius { get; set; }
        public List<string> BuiltFacilities { get; set; } = new List<string>();
        public List<string> FoodSources { get; set; } = new List<string>();
        public List<int[]> Walls { get; set; } = new List<int[]>();
        public List<List<int[]>> Trails { get; set; } = new List<List<int[]>>();
        public List<RegionalTerrainFeatureDef> Features { get; set; } = new List<RegionalTerrainFeatureDef>();
        public List<RegionalTerrainSiteDef> Sites { get; set; } = new List<RegionalTerrainSiteDef>();
        public List<int[]> Rocks { get; set; } = new List<int[]>();
        public List<int[]> SouthApproach { get; set; } = new List<int[]>();
        public string ClosureFeature { get; set; }
        public string AlternateFeature { get; set; }

        Dictionary<Tile, float> _height;

        public IEnumerable<Tile> Cells(string kind) => Features.Where(f => f.Kind == kind).SelectMany(f => f.Tiles).Select(Tile.From);

        public float HeightAt(Tile tile)
        {
            _height ??= Features.SelectMany(f => f.Tiles.Select(p => (Tile: Tile.From(p), f.Height)))
                .ToDictionary(p => p.Tile, p => p.Height);
            return _height.TryGetValue(tile, out float height) ? height : 0f;
        }
    }

    public sealed class RegionalTerrainVariantDef
    {
        public string Id { get; set; }
        public List<int[]> OpenWall { get; set; } = new List<int[]>();
        public List<int[]> Wall { get; set; } = new List<int[]>();
        public List<RegionalTerrainLayerDef> Layers { get; set; } = new List<RegionalTerrainLayerDef>();
        public List<List<int[]>> Trails { get; set; } = new List<List<int[]>>();
        public List<RegionalTerrainSiteDef> Sites { get; set; } = new List<RegionalTerrainSiteDef>();
        public List<int[]> SouthApproach { get; set; } = new List<int[]>();
    }

    public sealed class RegionalTerrainDef
    {
        public string Id { get; set; }
        public int[] Size { get; set; }
        public string Fallback { get; set; }
        public string ClosureFeature { get; set; }
        public string AlternateFeature { get; set; }
        public List<RegionalTerrainVariantDef> Variants { get; set; } = new List<RegionalTerrainVariantDef>();
    }

    public sealed class TerrainWorkDef
    {
        public TerrainConditionDef Wind { get; set; }
        public TerrainConditionDef Water { get; set; }
        public int CaveMaterial { get; set; }
        public bool UnreinforcedCollapse { get; set; }
        public int FordFood { get; set; }
        public int Importance { get; set; }
        public List<TerrainWorkOrderDef> Orders { get; set; } = new List<TerrainWorkOrderDef>();
    }

    public sealed class TerrainConditionDef
    {
        public int FromMinute { get; set; }
        public int Duration { get; set; }
    }

    public sealed class TerrainWorkOrderDef
    {
        public string Job { get; set; }
        public string Terrain { get; set; }
        public string Site { get; set; }
        public int Minutes { get; set; }
        public int Material { get; set; }
    }

    public sealed class RegionalTerrainsDef
    {
        public const string FileName = "terrains.json";
        public TerrainWorkDef Work { get; set; }
        public string Map { get; set; }
        public List<string> Campaigns { get; set; } = new List<string>();
        public List<string> Choices { get; set; } = new List<string>();
        public int TrailClearRadius { get; set; }
        public List<string> BuiltFacilities { get; set; } = new List<string>();
        public List<string> FoodSources { get; set; } = new List<string>();
        public List<RegionalTerrainDef> Regions { get; set; } = new List<RegionalTerrainDef>();
        public Dictionary<string, Dictionary<string, string>> Strings { get; set; } =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
    }
}
