using System.Linq;
using System.Collections.Generic;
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
        readonly Dictionary<SimTile, GameObject> _scenery = new Dictionary<SimTile, GameObject>();

        public void RemoveScenery(SimTile tile)
        {
            if (!_scenery.Remove(tile, out var scenery)) return;
            scenery.SetActive(false);
            if (Application.isPlaying) Destroy(scenery);
            else DestroyImmediate(scenery);
        }
        public static readonly Color Ground = new Color(0.47f, 0.62f, 0.38f);
        public static readonly Color Blocked = new Color(0.33f, 0.31f, 0.30f);
        public static readonly Color Slot = new Color(0.90f, 0.55f, 0.25f);
        public static readonly Color Tower = new Color(0.80f, 0.30f, 0.25f);
        public static readonly Color Workplace = new Color(0.93f, 0.82f, 0.38f);
        public static readonly Color Keep = new Color(0.45f, 0.55f, 0.75f);
        public static readonly Color Spawn = new Color(0.90f, 0.90f, 0.85f);

        public Grid Grid { get; private set; }
        Tilemap _tilemap;
        Talehold.Data.Text.Strings _strings;
        readonly System.Collections.Generic.List<Transform> _plates = new System.Collections.Generic.List<Transform>();

        /// <summary>이름표 크기를 카메라 배율에 맞춘다.</summary>
        public void ScaleLabels()
        {
            var scale = Vector3.one * LabelScale.Value;
            foreach (var p in _plates) p.localScale = scale;
        }

        /// <summary>말풍선에 덮인 장소 이름표를 흐리게 한다 (05 5.9 W6 말풍선 정리). covered는 이름표 판의 월드 사각형을 받는다.</summary>
        public void FadePlates(System.Func<Rect, bool> covered, float alpha)
        {
            foreach (var p in _plates)
            {
                var bg = p.GetComponent<SpriteRenderer>();
                if (bg == null) continue;
                var b = bg.bounds;
                float a = covered(new Rect(b.min.x, b.min.y, b.size.x, b.size.y)) ? alpha : 1f;
                bg.color = new Color(PlateFill.r, PlateFill.g, PlateFill.b, PlateFill.a * a);
                var tm = p.GetComponentInChildren<TextMesh>();
                if (tm != null) tm.color = new Color(PlateText.r, PlateText.g, PlateText.b, a);
            }
        }

        /// <summary>맵 해석 결과 (09 9.8 W6 프로그래머 아트). 테스트·스냅샷 확인용.</summary>
        public MapScenery.Layout Layout { get; private set; }

        public void Build(MapDef map, Talehold.Data.Text.Strings strings = null, PlaceholderArtBalance art = null)
        {
            _strings = strings;
            art = art ?? new PlaceholderArtBalance();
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

            // 지형 (09 9.8 W6 프로그래머 아트): 경계선 없는 칸, 성 안·밖, 길, 밭, 돌바닥
            var layout = MapScenery.Analyze(map, art);
            Layout = layout;
            var plain = NewTile(PlaceholderArt.Ground(0));
            var field = NewTile(PlaceholderArt.Ground(1));
            var paved = NewTile(PlaceholderArt.Ground(2));
            Color grass = PlaceholderArt.Hex(art.Grass), outside = PlaceholderArt.Hex(art.GrassOutside), path = PlaceholderArt.Hex(art.Path);
            Color stone = PlaceholderArt.Hex(art.Stone), paving = PlaceholderArt.Hex(art.Paving), fieldColor = PlaceholderArt.Hex(art.Field);
            var grid = map.Grid;
            int margin = Mathf.Max(0, art.Props.Margin); // 맵 둘레 성 밖 풀밭 (09 9.8 W6 소품·건물 외관)
            for (int y = -margin; y < grid.Height + margin; y++)
                for (int x = -margin; x < grid.Width + margin; x++)
                {
                    var t = new SimTile(x, y);
                    var cell = IsoMapping.ToCell(t);
                    float n = MapScenery.Noise(x, y);
                    UnityEngine.Tilemaps.Tile sprite = plain;
                    Color c;
                    bool inGrid = x >= 0 && y >= 0 && x < grid.Width && y < grid.Height;
                    if (!inGrid) c = outside;
                    else if (!grid.IsWalkable(t)) c = stone;
                    else if (layout.Paving.Contains(t)) { c = paving; sprite = paved; }
                    else if (layout.Field.Contains(t)) { c = fieldColor; sprite = field; }
                    else if (layout.Path.Contains(t)) c = path;
                    else c = layout.Inside.Contains(t) ? grass : outside;
                    c *= 0.94f + 0.1f * n; // 칸마다 작은 밝기 차이
                    c.a = 1f;
                    _tilemap.SetTile(cell, sprite);
                    _tilemap.SetColor(cell, c);
                }
            foreach (var zone in map.Zones)
                foreach (var sl in zone.Slots) Paint(SimTile.From(sl), Color.Lerp(path, stone, 0.5f)); // 배치 자리는 옅은 돌길

            // 성벽·망루·건물
            var wallColor = PlaceholderArt.Hex(art.Wall);
            var wallTop = PlaceholderArt.Hex(art.Stone);
            var wallSprite = PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, 0, 0, 0, 0), art.WallHeight, 0f, wallColor, wallTop, false);
            foreach (var t in layout.Walls.OrderBy(t => t.Y).ThenBy(t => t.X)) PlaceTile("Wall", wallSprite, t.X, t.Y);
            var towerSprite = PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, 0, 0, 0, 0), art.TowerHeight, art.RoofHeight, wallColor, PlaceholderArt.Hex(art.RoofDefault), true);
            foreach (var tower in map.Towers) PlaceTile("Tower " + tower.Id, towerSprite, tower.Pos[0], tower.Pos[1]);
            var placeTops = new System.Collections.Generic.Dictionary<string, Vector3>();
            foreach (var (tiles, place) in layout.Buildings)
            {
                int x0 = tiles.Min(t => t.X), x1 = tiles.Max(t => t.X), y0 = tiles.Min(t => t.Y), y1 = tiles.Max(t => t.Y);
                string key = place ?? "quarters";
                var roof = PlaceholderArt.Hex(art.Roofs.TryGetValue(key, out var hex) ? hex : art.RoofDefault);
                var facade = new PlaceholderArt.Facade
                {
                    Door = PlaceholderArt.Hex(art.Props.Door), Window = PlaceholderArt.Hex(art.Props.Window), Chimney = wallTop,
                    HasChimney = place != null && art.Props.Chimneys.Contains(place),
                };
                PlaceAt("Building " + key, PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, x0, y0, x1, y1), art.BuildingHeight, art.RoofHeight, wallColor, roof, true, facade));
                if (place != null && !placeTops.ContainsKey(place))
                    placeTops[place] = IsoMapping.ToWorld(Grid, (x0 + x1) / 2f, (y0 + y1) / 2f) + new Vector3(0f, art.BuildingHeight + art.RoofHeight + 0.35f, 0f);
            }
            // 성채: 네 모서리 탑
            if (map.Keep.Area.Count == 2)
            {
                var a = SimTile.From(map.Keep.Area[0]);
                var b = SimTile.From(map.Keep.Area[1]);
                PlaceTile("Keep Tower", towerSprite, a.X, a.Y);
                PlaceTile("Keep Tower", towerSprite, b.X, a.Y);
                PlaceTile("Keep Tower", towerSprite, a.X, b.Y);
                PlaceTile("Keep Tower", towerSprite, b.X, b.Y);
            }
            // 건물이 없는 작업장(농장·성채 제외)에는 작은 천막
            foreach (var key in map.Workplaces.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
            {
                if (placeTops.ContainsKey(key) || key == "farm" || key == "keep") continue;
                var p = SimTile.From(map.Workplaces[key][0]);
                var roof = PlaceholderArt.Hex(art.Roofs.TryGetValue(key, out var hex) ? hex : art.RoofDefault);
                PlaceAt("Stall " + key, PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, p.X + 0.2f, p.Y + 0.2f, p.X - 0.2f, p.Y - 0.2f), art.WallHeight, art.RoofHeight * 0.6f, wallColor, roof, true));
            }

            Props(layout, art, wallTop);

            // 이름표: 구역은 첫 자리 위, 작업장은 건물 지붕 위(없으면 그 칸 위)
            foreach (var zone in map.Zones) Label(zone.Id, IsoMapping.ToWorld(Grid, zone.Slots[0][0], zone.Slots[0][1]) + new Vector3(0f, 0.75f, 0f));
            foreach (var key in map.Workplaces.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
            {
                var p = map.Workplaces[key][0];
                Label(key, placeTops.TryGetValue(key, out var top) ? top : IsoMapping.ToWorld(Grid, p[0], p[1]) + new Vector3(0f, 0.9f, 0f));
            }
        }

        /// <summary>소품을 놓는다 (09 9.8 W6 소품·건물 외관). 바닥 앞쪽 점으로 정렬.</summary>
        void Props(MapScenery.Layout layout, PlaceholderArtBalance art, Color stone)
        {
            var pb = art.Props;
            var wood = PlaceholderArt.Hex(pb.Wood);
            var parent = new GameObject("Props").transform;
            parent.SetParent(transform, false);
            foreach (var prop in layout.Props)
            {
                var foot = IsoMapping.ToWorld(Grid, prop.X, prop.Y);
                switch (prop.Kind)
                {
                    case "fence":
                    {
                        // 변 양 끝: 북(y-0.5)·동(x+0.5)·남(y+0.5)·서(x-0.5)
                        float x = prop.X, y = prop.Y;
                        Vector2 a, b;
                        switch (prop.Dir)
                        {
                            case 0: a = IsoMapping.ToWorld(Grid, x - 0.5f, y - 0.5f); b = IsoMapping.ToWorld(Grid, x + 0.5f, y - 0.5f); break;
                            case 1: a = IsoMapping.ToWorld(Grid, x + 0.5f, y - 0.5f); b = IsoMapping.ToWorld(Grid, x + 0.5f, y + 0.5f); break;
                            case 2: a = IsoMapping.ToWorld(Grid, x - 0.5f, y + 0.5f); b = IsoMapping.ToWorld(Grid, x + 0.5f, y + 0.5f); break;
                            default: a = IsoMapping.ToWorld(Grid, x - 0.5f, y - 0.5f); b = IsoMapping.ToWorld(Grid, x - 0.5f, y + 0.5f); break;
                        }
                        PlaceAt("Fence", PlaceholderArt.Fence(a, b, wood), parent);
                        break;
                    }
                    case "crate":
                        PlaceAt("Crate", PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, prop.X + 0.28f, prop.Y + 0.28f, prop.X - 0.28f, prop.Y - 0.28f), 0.3f, 0f, wood, Color.Lerp(wood, Color.white, 0.2f), false), parent);
                        break;
                    case "table":
                        PlaceAt("Table", PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, prop.X + 0.18f, prop.Y + 0.18f, prop.X - 0.18f, prop.Y - 0.18f), 0.22f, 0f, Color.Lerp(wood, Color.black, 0.2f), wood, false), parent);
                        break;
                    case "anvil":
                    {
                        var iron = PlaceholderArt.Hex(pb.Iron);
                        PlaceAt("Anvil", PlaceholderArt.Box(PlaceholderArt.Footprint(Grid, prop.X + 0.3f, prop.Y + 0.34f, prop.X - 0.3f, prop.Y - 0.34f), 0.22f, 0f, iron, Color.Lerp(iron, Color.white, 0.25f), false), parent);
                        break;
                    }
                    default:
                    {
                        var sprite = prop.Kind == MapScenery.RockKind
                            ? Resources.Load<Sprite>("Pixel2D/Props/" + World3D.MapView2D.RockSprite(prop.Tile))
                            : PlaceholderArt.PropSprite(prop.Kind, pb, stone);
                        if (sprite == null) break;
                        var go = new GameObject(prop.Kind);
                        go.transform.SetParent(parent, false);
                        if (prop.Kind == MapScenery.TreeKind || prop.Kind == MapScenery.RockKind)
                            _scenery[prop.Tile] = go;
                        go.transform.position = foot + new Vector3(0f, prop.Lift, 0f);
                        go.transform.localScale = Vector3.one * prop.Scale;
                        var sr = go.AddComponent<SpriteRenderer>();
                        sr.sprite = sprite;
                        sr.flipX = prop.Flip;
                        // 깃발은 탑 바닥 앞쪽 점보다 조금 앞으로 정렬해 탑 위에 그린다
                        float sortY = prop.Lift > 0f ? foot.y - Grid.cellSize.y * 0.5f - 0.01f : foot.y;
                        sr.sortingOrder = SortingOrders.Characters - Mathf.RoundToInt(sortY * 100f);
                        break;
                    }
                }
            }
        }

        static UnityEngine.Tilemaps.Tile NewTile(Sprite sprite)
        {
            var tile = ScriptableObject.CreateInstance<UnityEngine.Tilemaps.Tile>();
            tile.sprite = sprite;
            tile.flags = TileFlags.None;
            tile.colliderType = UnityEngine.Tilemaps.Tile.ColliderType.None;
            return tile;
        }

        /// <summary>(0,0) 칸에 그린 한 칸짜리 상자를 (x, y) 칸으로 옮겨 놓는다.</summary>
        void PlaceTile(string name, (Sprite sprite, Vector2 origin, float frontY) box, int x, int y)
        {
            var offset = (Vector2)(IsoMapping.ToWorld(Grid, x, y) - IsoMapping.ToWorld(Grid, 0, 0));
            PlaceAt(name, (box.sprite, box.origin + offset, box.frontY + offset.y));
        }

        void PlaceAt(string name, (Sprite sprite, Vector2 origin, float frontY) box, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : transform, false);
            go.transform.position = new Vector3(box.origin.x, box.origin.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = box.sprite;
            sr.sortingOrder = SortingOrders.Characters - Mathf.RoundToInt(box.frontY * 100f); // 바닥 앞쪽 점으로 정렬 (09 9.8)
        }

        void Paint(SimTile t, Color c)
        {
            var cell = IsoMapping.ToCell(t);
            if (_tilemap.HasTile(cell)) _tilemap.SetColor(cell, c);
        }

        static readonly Color PlateFill = new Color(0.96f, 0.92f, 0.82f, 0.92f);
        static readonly Color PlateText = new Color(0.23f, 0.17f, 0.12f);

        /// <summary>장소 이름표 (07 7.3 W6 UI 2차): place.{id} 한국어 이름을 둥근 판 위에. 건물·주민보다 위.</summary>
        void Label(string id, Vector3 pos)
        {
            string text = _strings != null && _strings.Has("place." + id) ? _strings.Get("place." + id) : id;
            var plate = new GameObject("Plate " + id);
            _plates.Add(plate.transform);
            plate.transform.SetParent(transform, false);
            plate.transform.position = pos;
            var bg = plate.AddComponent<SpriteRenderer>();
            bg.sprite = Ui.UiTheme.WorldPlate;
            bg.drawMode = SpriteDrawMode.Sliced;
            bg.color = PlateFill;
            bg.sortingOrder = SortingOrders.PlaceLabels;
            var tm = WhiteboxSprites.Label(plate.transform, text, Vector3.zero, PlateText, SortingOrders.PlaceLabels + 1, 0.13f);
            tm.anchor = TextAnchor.MiddleCenter;
            tm.fontStyle = FontStyle.Bold;
            var size = tm.GetComponent<MeshRenderer>().bounds.size;
            bg.size = new Vector2(size.x + 0.4f, Mathf.Max(size.y, 0.3f) + 0.18f);
        }
    }

    /// <summary>
    /// 맵 위 글자(장소 이름표·주민 이름·말풍선)의 배율 (09 9.8 W6). 카메라를 확대해도 글자가 화면에서 거의 같은 크기로 보이게
    /// 직교 크기 비율의 0.6제곱으로 줄인다(다 상쇄하면 너무 작다). 부트스트랩이 프레임마다 정한다.
    /// </summary>
    public static class LabelScale
    {
        public static float Value { get; private set; } = 1f;
        public static void Set(float orthographicSize, float reference) => Value = Mathf.Clamp(Mathf.Pow(orthographicSize / Mathf.Max(0.01f, reference), 0.6f), 0.45f, 1.4f); // 확대 비율의 일부만 줄인다
    }

    /// <summary>정렬 순서. 캐릭터는 화면 y로 정렬한다.</summary>
    public static class SortingOrders
    {
        public const int Ground = -30000;
        public const int MapLabels = -29000;
        public const int Characters = 0;
        public const int PlaceLabels = 15000;
        public const int CharacterLabels = 20000;
        public const int Bubbles = 25000;
    }
}
