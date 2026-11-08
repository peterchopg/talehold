using System.Linq;
using Talehold.Data;
using UnityEngine;
using UnityEngine.Tilemaps;
using SimTile = Talehold.Data.Tile;

namespace Talehold.View.Map
{
    /// <summary>
    /// 맵 JSON을 아이소메트릭 Tilemap으로 그린다(화이트박스, 09 9.6). 걸을 수 있는 칸·막힌 칸·구역 슬롯·작업장·성채를 색으로 구분한다.
    /// Sim 상태를 읽기만 한다.
    /// </summary>
    public sealed class WhiteboxMapView : MonoBehaviour
    {
        public static readonly Color Ground = new Color(0.47f, 0.62f, 0.38f);
        public static readonly Color Blocked = new Color(0.33f, 0.31f, 0.30f);
        public static readonly Color Slot = new Color(0.90f, 0.55f, 0.25f);
        public static readonly Color Tower = new Color(0.80f, 0.30f, 0.25f);
        public static readonly Color Workplace = new Color(0.93f, 0.82f, 0.38f);
        public static readonly Color Keep = new Color(0.45f, 0.55f, 0.75f);
        public static readonly Color Spawn = new Color(0.90f, 0.90f, 0.85f);

        public Grid Grid { get; private set; }
        Tilemap _tilemap;

        public void Build(MapDef map)
        {
            // 09 9.5: Grid 셀 (1, 0.5), 아이소메트릭 Z as Y. Tilemap Renderer는 화면 뒤쪽부터 그린다.
            Grid = gameObject.AddComponent<Grid>();
            Grid.cellLayout = GridLayout.CellLayout.IsometricZAsY;
            Grid.cellSize = new Vector3(1f, 0.5f, 1f);

            var tmGo = new GameObject("Ground");
            tmGo.transform.SetParent(transform, false);
            _tilemap = tmGo.AddComponent<Tilemap>();
            var renderer = tmGo.AddComponent<TilemapRenderer>();
            renderer.sortingOrder = SortingOrders.Ground;
            renderer.mode = TilemapRenderer.Mode.Individual;

            var tile = ScriptableObject.CreateInstance<UnityEngine.Tilemaps.Tile>();
            tile.sprite = WhiteboxSprites.Diamond();
            tile.flags = TileFlags.None;
            tile.colliderType = UnityEngine.Tilemaps.Tile.ColliderType.None;

            var grid = map.Grid;
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    var t = new SimTile(x, y);
                    var cell = IsoMapping.ToCell(t);
                    _tilemap.SetTile(cell, tile);
                    _tilemap.SetColor(cell, grid.IsWalkable(t) ? Ground : Blocked);
                }

            if (map.Keep.Area.Count == 2)
            {
                var a = SimTile.From(map.Keep.Area[0]);
                var b = SimTile.From(map.Keep.Area[1]);
                for (int y = a.Y; y <= b.Y; y++)
                    for (int x = a.X; x <= b.X; x++)
                        Paint(new SimTile(x, y), Keep);
                Label("keep", new SimTile((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            }

            foreach (var zone in map.Zones)
            {
                foreach (var s in zone.Slots) Paint(SimTile.From(s), Slot);
                Label(zone.Id, SimTile.From(zone.Slots[0]));
            }
            foreach (var tower in map.Towers) Paint(SimTile.From(tower.Pos), Tower);

            foreach (var key in map.Workplaces.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
            {
                var points = map.Workplaces[key];
                foreach (var p in points) Paint(SimTile.From(p), Workplace);
                Label(key, SimTile.From(points[0]));
            }
            if (map.Spawn != null) Paint(SimTile.From(map.Spawn), Spawn);
        }

        void Paint(SimTile t, Color c)
        {
            var cell = IsoMapping.ToCell(t);
            if (_tilemap.HasTile(cell)) _tilemap.SetColor(cell, c);
        }

        void Label(string text, SimTile at)
        {
            var pos = IsoMapping.ToWorld(Grid, at.X, at.Y) + new Vector3(0f, 0.15f, 0f);
            WhiteboxSprites.Label(transform, text, transform.InverseTransformPoint(pos), new Color(1f, 1f, 1f, 0.75f), SortingOrders.MapLabels, 0.07f);
        }
    }

    /// <summary>정렬 순서. 캐릭터는 화면 y로 정렬한다.</summary>
    public static class SortingOrders
    {
        public const int Ground = -30000;
        public const int MapLabels = -29000;
        public const int Characters = 0;
        public const int CharacterLabels = 20000;
        public const int Bubbles = 25000;
    }
}
