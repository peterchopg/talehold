using System;
using System.Collections.Generic;
using Talehold.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 조립 건물(09 9.0.6 조립 건물 시험): BuildingDef(범위·문·칸막이)로 기단·벽·목골조·지붕을 실행 중에 짓고
    /// 특징 부품(문·창·굴뚝·간판·등불, VARCO)을 끼운다. 지붕·위 벽은 Upper 묶음이라 실내가 열리면 숨긴다(15.2).
    /// 메시 계산은 순수 함수(EditMode 시험), 물체 만들기는 Build.
    /// </summary>
    public static class ModularBuilding
    {
        public sealed class Result
        {
            public GameObject Root;
            /// <summary>열린 실내에서 숨기는 것: 지붕·위 벽·목골조·창·문짝·지붕 위 부품.</summary>
            public Transform Upper;
            /// <summary>늘 보이는 것: 기단·허리 아래 벽.</summary>
            public Transform Lower;
            /// <summary>여닫는 문짝(09 9.0.6). 문틀·문짝이 나뉜 문만.</summary>
            public readonly List<Door> Doors = new List<Door>();
        }

        /// <summary>문짝 하나: 경첩 축(Pivot)을 돌려 연다. 열린 정도 0~1.</summary>
        public sealed class Door
        {
            public Tile Tile;
            /// <summary>문 칸 바닥 가운데(월드).</summary>
            public Vector3 Center;
            public Transform Pivot;
            public Quaternion Closed;
            public float Open;
        }

        /// <summary>문 여닫기 한 걸음: 주민이 가까이 있으면 열고(1), 없으면 닫는다(0). 돌려준 열림 정도.</summary>
        public static float StepDoor(float open, bool someoneNear, float openAngle, float speed, float dt)
        {
            float target = someoneNear ? 1f : 0f;
            float step = openAngle > 0 ? speed * dt / openAngle : 1f;
            return Mathf.MoveTowards(open, target, step);
        }

        /// <summary>문짝 회전: 닫힌 회전에 실내 쪽으로 열림 정도 × 여는 각도.</summary>
        public static Quaternion DoorRotation(Quaternion closed, float open, float openAngle) => closed * Quaternion.Euler(0, -openAngle * Mathf.SmoothStep(0, 1, open), 0);

        /// <summary>지붕 한 덩어리: 칸 범위(벽 칸 포함), 별채 여부.</summary>
        public readonly struct RoofBlock
        {
            public readonly RectInt Area;
            public readonly bool Annex;
            public RoofBlock(RectInt area, bool annex) { Area = area; Annex = annex; }
        }

        // ───────── 순수 계산 ─────────

        /// <summary>
        /// 지붕 덩어리: 칸막이가 건물 안을 끝에서 끝까지(실내 전체 길이) 가르면 그 선(칸막이 칸 포함)으로 나눈다.
        /// 가장 넓은 덩어리가 본채, 나머지는 별채.
        /// </summary>
        public static List<RoofBlock> RoofBlocks(BuildingDef def)
        {
            var list = new List<RoofBlock>();
            if (def == null || !def.Valid) return list;
            int x0 = def.Rect[0], y0 = def.Rect[1], w = def.Rect[2], h = def.Rect[3];
            var cutsX = new List<int>();
            var cutsY = new List<int>();
            foreach (var p in def.Partitions)
            {
                if (p == null || p.Length != 4) continue;
                int ax = Math.Min(p[0], p[2]), bx = Math.Max(p[0], p[2]), ay = Math.Min(p[1], p[3]), by = Math.Max(p[1], p[3]);
                if (ax == bx && ay <= y0 + 1 && by >= y0 + h - 2 && ax > x0 && ax < x0 + w - 1) cutsX.Add(ax);
                else if (ay == by && ax <= x0 + 1 && bx >= x0 + w - 2 && ay > y0 && ay < y0 + h - 1) cutsY.Add(ay);
            }
            cutsX.Sort(); cutsY.Sort();
            var xs = new List<int> { x0 }; xs.AddRange(cutsX); xs.Add(x0 + w - 1);
            var ys = new List<int> { y0 }; ys.AddRange(cutsY); ys.Add(y0 + h - 1);
            var blocks = new List<RectInt>();
            for (int i = 0; i + 1 < xs.Count; i++)
                for (int j = 0; j + 1 < ys.Count; j++)
                    blocks.Add(new RectInt(xs[i], ys[j], xs[i + 1] - xs[i] + 1, ys[j + 1] - ys[j] + 1)); // 칸막이 칸은 양쪽이 나눠 가진다
            int main = 0;
            for (int i = 1; i < blocks.Count; i++)
                if (blocks[i].width * blocks[i].height > blocks[main].width * blocks[main].height) main = i;
            for (int i = 0; i < blocks.Count; i++) list.Add(new RoofBlock(blocks[i], i != main));
            return list;
        }

        /// <summary>벽 칸(테두리·칸막이, 문 제외)을 y0~y1 높이의 띠로(ShellMesh와 같은 이음 규칙).</summary>
        public static Mesh WallMesh(BuildingDef def, float y0, float y1, float thickness) => WallMesh(def, y0, (x, y) => y1, thickness);

        /// <summary>벽 띠, 칸마다 윗높이가 다르다(별채 벽은 낮은 처마까지). 이음 팔은 두 칸 중 낮은 쪽 높이.</summary>
        public static Mesh WallMesh(BuildingDef def, float y0, Func<int, int, float> top, float thickness)
        {
            var b = new MeshBuilder();
            if (def != null && def.Valid)
            {
                float h = thickness * 0.5f;
                ForWalls(def, (x, y) =>
                {
                    float t = top(x, y);
                    if (t > y0) b.Box(new Vector3(x - h, y0, -y - h), new Vector3(x + h, t, -y + h));
                    float tx = Mathf.Min(t, top(x + 1, y)), ty = Mathf.Min(t, top(x, y + 1));
                    if (def.IsWall(new Tile(x + 1, y)) && tx > y0) b.Box(new Vector3(x + h, y0, -y - h), new Vector3(x + 1 - h, tx, -y + h));
                    if (def.IsWall(new Tile(x, y + 1)) && ty > y0) b.Box(new Vector3(x - h, y0, -y - 1 + h), new Vector3(x + h, ty, -y - h));
                });
            }
            return b.Mesh("Walls");
        }

        /// <summary>
        /// 문 둘레(09 9.0.6): 문 칸은 벽이 비어 문틀 위·옆으로 하늘이 보였다. 문 칸마다 이웃 벽 면에서 면까지
        /// 문 위 벽(문 꼭대기 → 처마)과 문 옆 벽(문 구멍 반폭 openingHalf 바깥)을 채운다. 허리 아래(low)·위(high)로 나눈다.
        /// lintel = 문 꼭대기의 나무 인방(굵기 lintelHeight, 벽보다 조금 두껍게). doorTop(x, y) = 그 문 칸의 문 꼭대기 높이.
        /// </summary>
        public static (Mesh low, Mesh high, Mesh lintel) DoorSurroundMesh(BuildingDef def, Func<int, int, float> eave, Func<int, int, float> doorTop,
            float y0, float waist, float thickness, float openingHalf, float lintelHeight)
        {
            var lo = new MeshBuilder();
            var hi = new MeshBuilder();
            var li = new MeshBuilder();
            if (def != null && def.Valid)
            {
                float h = thickness * 0.5f, lt = thickness * 0.6f;
                foreach (var d in def.Doors)
                {
                    if (d == null || d.Length != 2) continue;
                    int x = d[0], y = d[1];
                    bool alongX = def.IsWall(new Tile(x - 1, y)) || def.IsWall(new Tile(x + 1, y));
                    float c = alongX ? x : -y;          // 벽을 따라가는 축의 문 가운데
                    float a = c - (1 - h), b = c + (1 - h); // 이웃 벽 상자 면에서 면까지
                    float top = doorTop(x, y), e = eave(x, y);
                    void Span(MeshBuilder mb, float s0, float s1, float z0, float z1)
                    {
                        if (z1 <= z0 || s1 <= s0) return;
                        if (alongX) mb.Box(new Vector3(s0, z0, -y - h), new Vector3(s1, z1, -y + h));
                        else mb.Box(new Vector3(x - h, z0, s0), new Vector3(x + h, z1, s1));
                    }
                    // 문 옆(양쪽): 허리 아래 / 허리 위 ~ 문 꼭대기
                    foreach (var (s0, s1) in new[] { (a, c - openingHalf), (c + openingHalf, b) })
                    {
                        Span(lo, s0, s1, y0, Mathf.Min(waist, top));
                        Span(hi, s0, s1, waist, top);
                    }
                    // 문 위: 문 꼭대기 ~ 처마(이웃 벽 면까지)
                    Span(hi, a, b, top, e);
                    // 인방: 문 꼭대기에 나무 들보(벽보다 조금 두껍게)
                    if (alongX) li.Box(new Vector3(a, top - lintelHeight * 0.5f, -y - lt), new Vector3(b, top + lintelHeight * 0.5f, -y + lt));
                    else li.Box(new Vector3(x - lt, top - lintelHeight * 0.5f, a), new Vector3(x + lt, top + lintelHeight * 0.5f, b));
                }
            }
            return (lo.Mesh("DoorSurroundLow"), hi.Mesh("DoorSurroundHigh"), li.Mesh("Lintel"));
        }

        /// <summary>칸의 처마 높이: 그 칸을 덮는 지붕 덩어리 중 가장 높은 처마(본채 wallHeight, 별채 − annexDrop).</summary>
        public static float EaveAt(List<RoofBlock> blocks, int x, int y, float wallHeight, float annexDrop)
        {
            float best = -1f;
            foreach (var k in blocks)
                if (x >= k.Area.xMin && x < k.Area.xMax && y >= k.Area.yMin && y < k.Area.yMax)
                    best = Mathf.Max(best, wallHeight - (k.Annex ? annexDrop : 0f));
            return best < 0 ? wallHeight : best;
        }

        /// <summary>기단: 바깥 테두리 칸(문 칸 포함) 아래 돌띠. 벽보다 extra만큼 두껍다.</summary>
        public static Mesh FoundationMesh(BuildingDef def, float height, float thickness)
        {
            var b = new MeshBuilder();
            if (def != null && def.Valid)
            {
                float h = thickness * 0.5f;
                for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                    for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                    {
                        var t = new Tile(x, y);
                        if (!def.IsBorder(t)) continue;
                        b.Box(new Vector3(x - h, 0, -y - h), new Vector3(x + h, height, -y + h));
                        if (def.IsBorder(new Tile(x + 1, y))) b.Box(new Vector3(x + h, 0, -y - h), new Vector3(x + 1 - h, height, -y + h));
                        if (def.IsBorder(new Tile(x, y + 1))) b.Box(new Vector3(x - h, 0, -y - 1 + h), new Vector3(x + h, height, -y - h));
                    }
            }
            return b.Mesh("Foundation");
        }

        /// <summary>목골조: 바깥 모서리와 every 칸마다 기둥, 처마 높이 들보.</summary>
        public static Mesh TimberMesh(BuildingDef def, float wallHeight, float size, int every) =>
            TimberMesh(def, RoofBlocks(def), wallHeight, 0f, size, every, -1f);

        /// <summary>목골조: 기둥은 그 칸의 처마까지, 들보는 덩어리마다 그 처마 높이로 네 변.</summary>
        public static Mesh TimberMesh(BuildingDef def, List<RoofBlock> blocks, float wallHeight, float annexDrop, float size, int every, float waist)
        {
            var b = new MeshBuilder();
            if (def == null || !def.Valid) return b.Mesh("Timber");
            float s = size * 0.5f;
            int x0 = def.Rect[0], y0 = def.Rect[1], x1 = def.Rect[0] + def.Rect[2] - 1, y1 = def.Rect[1] + def.Rect[3] - 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var t = new Tile(x, y);
                    if (!def.IsBorder(t) || def.IsDoor(t)) continue;
                    bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
                    int along = (y == y0 || y == y1) ? x - x0 : y - y0;
                    if (corner || (every > 0 && along % every == 0))
                        b.Box(new Vector3(x - s, 0, -y - s), new Vector3(x + s, EaveAt(blocks, x, y, wallHeight, annexDrop) + 0.05f, -y + s));
                }
            float bt = size * 0.55f;
            foreach (var k in blocks)
            {
                float e = wallHeight - (k.Annex ? annexDrop : 0f);
                int ax = k.Area.xMin, bx = k.Area.xMax - 1, ay = k.Area.yMin, by = k.Area.yMax - 1;
                b.Box(new Vector3(ax - s, e - bt, -ay - s), new Vector3(bx + s, e + 0.05f, -ay + s));
                b.Box(new Vector3(ax - s, e - bt, -by - s), new Vector3(bx + s, e + 0.05f, -by + s));
                b.Box(new Vector3(ax - s, e - bt, -by - s), new Vector3(ax + s, e + 0.05f, -ay + s));
                b.Box(new Vector3(bx - s, e - bt, -by - s), new Vector3(bx + s, e + 0.05f, -ay + s));
            }
            if (waist > 0) // 허리 들보: 돌 띠 위 바깥 네 변(문 칸은 건너뛴다)
            {
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var t = new Tile(x, y);
                        if (!def.IsBorder(t) || def.IsDoor(t)) continue;
                        b.Box(new Vector3(x - s, waist - bt * 0.5f, -y - s), new Vector3(x + s, waist + bt * 0.5f, -y + s));
                        if (def.IsBorder(new Tile(x + 1, y)) && !def.IsDoor(new Tile(x + 1, y))) b.Box(new Vector3(x + s, waist - bt * 0.5f, -y - s), new Vector3(x + 1 - s, waist + bt * 0.5f, -y + s));
                        if (def.IsBorder(new Tile(x, y + 1)) && !def.IsDoor(new Tile(x, y + 1))) b.Box(new Vector3(x - s, waist - bt * 0.5f, -y - 1 + s), new Vector3(x + s, waist + bt * 0.5f, -y - s));
                    }
            }
            return b.Mesh("Timber");
        }

        /// <summary>
        /// 박공지붕 한 덩어리: 긴 축을 따라 용마루. 경사면 두 장(roof) + 박공 삼각형 두 장(gable, 벽 재질).
        /// 벽 중심선 기준, 처마는 overhang만큼 내민다. eave = 처마 높이. 용마루 높이를 돌려준다.
        /// </summary>
        public static (Mesh roof, Mesh gable, float ridge) RoofMesh(RectInt block, float eave, float pitch, float overhang, float uvScale)
        {
            float xa = block.xMin, xb = block.xMax - 1, za = -block.yMin, zb = -(block.yMax - 1); // 벽 중심선(za > zb)
            bool alongX = block.width >= block.height;
            float half = alongX ? (za - zb) * 0.5f : (xb - xa) * 0.5f;
            float ridge = eave + half * pitch; // 처마 끝(eave − drop)에서 같은 기울기로 올라간 꼭대기
            var r = new MeshBuilder();
            var g = new MeshBuilder();
            float drop = overhang * pitch; // 처마를 내밀면 그만큼 낮아진다
            if (alongX)
            {
                float zm = (za + zb) * 0.5f, x0 = xa - overhang, x1 = xb + overhang;
                float slope = Mathf.Sqrt((half + overhang) * (half + overhang) + (ridge - eave + drop) * (ridge - eave + drop)) ;
                // 남쪽 경사(z 작은 쪽 = zb 쪽 = 화면 앞)
                r.Quad(new Vector3(x0, eave - drop, zb - overhang), new Vector3(x1, eave - drop, zb - overhang), new Vector3(x1, ridge, zm), new Vector3(x0, ridge, zm),
                       new Vector2(0, 0) * uvScale, new Vector2(x1 - x0, 0) * uvScale, new Vector2(x1 - x0, slope) * uvScale, new Vector2(0, slope) * uvScale);
                r.Quad(new Vector3(x1, eave - drop, za + overhang), new Vector3(x0, eave - drop, za + overhang), new Vector3(x0, ridge, zm), new Vector3(x1, ridge, zm),
                       new Vector2(0, 0) * uvScale, new Vector2(x1 - x0, 0) * uvScale, new Vector2(x1 - x0, slope) * uvScale, new Vector2(0, slope) * uvScale);
                float gr = ridge;
                g.Tri(new Vector3(xa, eave, zb), new Vector3(xa, eave, za), new Vector3(xa, gr, zm));
                g.Tri(new Vector3(xb, eave, za), new Vector3(xb, eave, zb), new Vector3(xb, gr, zm));
            }
            else
            {
                float xm = (xa + xb) * 0.5f, z0 = za + overhang, z1 = zb - overhang;
                float slope = Mathf.Sqrt((half + overhang) * (half + overhang) + (ridge - eave + drop) * (ridge - eave + drop));
                r.Quad(new Vector3(xa - overhang, eave - drop, z0), new Vector3(xa - overhang, eave - drop, z1), new Vector3(xm, ridge, z1), new Vector3(xm, ridge, z0),
                       new Vector2(0, 0) * uvScale, new Vector2(z0 - z1, 0) * uvScale, new Vector2(z0 - z1, slope) * uvScale, new Vector2(0, slope) * uvScale);
                r.Quad(new Vector3(xb + overhang, eave - drop, z1), new Vector3(xb + overhang, eave - drop, z0), new Vector3(xm, ridge, z0), new Vector3(xm, ridge, z1),
                       new Vector2(0, 0) * uvScale, new Vector2(z0 - z1, 0) * uvScale, new Vector2(z0 - z1, slope) * uvScale, new Vector2(0, slope) * uvScale);
                float gr = ridge;
                g.Tri(new Vector3(xa, eave, zb), new Vector3(xb, eave, zb), new Vector3(xm, gr, zb));
                g.Tri(new Vector3(xb, eave, za), new Vector3(xa, eave, za), new Vector3(xm, gr, za));
            }
            return (r.Mesh("Roof", true), g.Mesh("Gable", true), ridge);
        }

        /// <summary>
        /// 지붕 장식(나무): 용마루 덮개, 박공 끝 판(경사 두 변 × 양 끝), 처마 끝 판(양쪽), 박공면 기둥(가운데 + 1/4 지점 둘).
        /// 굵기 trim, 박공 기둥 굵기 post. RoofMesh와 같은 좌표 규칙.
        /// </summary>
        public static Mesh RoofTrimMesh(RectInt block, float eave, float pitch, float overhang, float trim, float post)
        {
            var b = new MeshBuilder();
            float xa = block.xMin, xb = block.xMax - 1, za = -block.yMin, zb = -(block.yMax - 1);
            bool alongX = block.width >= block.height;
            float half = alongX ? (za - zb) * 0.5f : (xb - xa) * 0.5f;
            float ridge = eave + half * pitch, drop = overhang * pitch, low = eave - drop;
            float ps = post * 0.5f;
            if (alongX)
            {
                float zm = (za + zb) * 0.5f, x0 = xa - overhang, x1 = xb + overhang, zf = zb - overhang, zk = za + overhang;
                b.Beam(new Vector3(x0, ridge, zm), new Vector3(x1, ridge, zm), Vector3.forward, trim * 1.6f, trim, trim * 0.35f);
                foreach (var x in new[] { x0, x1 })
                {
                    b.Beam(new Vector3(x, low, zf), new Vector3(x, ridge, zm), Vector3.right, trim * 0.7f, trim * 1.3f, trim * 0.3f);
                    b.Beam(new Vector3(x, low, zk), new Vector3(x, ridge, zm), Vector3.right, trim * 0.7f, trim * 1.3f, trim * 0.3f);
                }
                b.Beam(new Vector3(x0, low, zf), new Vector3(x1, low, zf), Vector3.forward, trim * 0.7f, trim * 1.3f, 0f);
                b.Beam(new Vector3(x0, low, zk), new Vector3(x1, low, zk), Vector3.forward, trim * 0.7f, trim * 1.3f, 0f);
                foreach (var x in new[] { xa, xb })
                    foreach (var f in new[] { 0f, -0.5f, 0.5f })
                    {
                        float z = zm + f * half, top = eave + (half - Mathf.Abs(z - zm)) * pitch;
                        b.Box(new Vector3(x - ps, eave - 0.05f, z - ps), new Vector3(x + ps, top, z + ps));
                    }
            }
            else
            {
                float xm = (xa + xb) * 0.5f, z0 = za + overhang, z1 = zb - overhang, xl = xa - overhang, xr = xb + overhang;
                b.Beam(new Vector3(xm, ridge, z1), new Vector3(xm, ridge, z0), Vector3.right, trim * 1.6f, trim, trim * 0.35f);
                foreach (var z in new[] { z0, z1 })
                {
                    b.Beam(new Vector3(xl, low, z), new Vector3(xm, ridge, z), Vector3.forward, trim * 0.7f, trim * 1.3f, trim * 0.3f);
                    b.Beam(new Vector3(xr, low, z), new Vector3(xm, ridge, z), Vector3.forward, trim * 0.7f, trim * 1.3f, trim * 0.3f);
                }
                b.Beam(new Vector3(xl, low, z1), new Vector3(xl, low, z0), Vector3.right, trim * 0.7f, trim * 1.3f, 0f);
                b.Beam(new Vector3(xr, low, z1), new Vector3(xr, low, z0), Vector3.right, trim * 0.7f, trim * 1.3f, 0f);
                foreach (var z in new[] { za, zb })
                    foreach (var f in new[] { 0f, -0.5f, 0.5f })
                    {
                        float x = xm + f * half, top = eave + (half - Mathf.Abs(x - xm)) * pitch;
                        b.Box(new Vector3(x - ps, eave - 0.05f, z - ps), new Vector3(x + ps, top, z + ps));
                    }
            }
            return b.Mesh("RoofTrim");
        }

        /// <summary>
        /// 벽 안면 징두리 판(09 9.0.6 실내 꾸밈): 방 칸에 맞닿은 벽 칸의 그 방 쪽 면에 두께 thickness, 높이 0~height.
        /// 벽 중심선에서 wallThickness/2 떨어진 면에 붙인다.
        /// </summary>
        public static Mesh LiningMesh(BuildingDef def, float wallThickness, float thickness, float height)
        {
            var b = new MeshBuilder();
            if (def == null || !def.Valid) return b.Mesh("Lining");
            float f = wallThickness * 0.5f;
            for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                {
                    var t = new Tile(x, y);
                    if (!InteriorDressing.IsFloor(def, t)) continue;
                    // 이웃 벽 칸 쪽 면: 벽 중심(이웃 칸)에서 방 쪽으로 f
                    if (def.IsWall(new Tile(x + 1, y))) b.Box(new Vector3(x + 1 - f - thickness, 0, -y - 0.5f), new Vector3(x + 1 - f, height, -y + 0.5f));
                    if (def.IsWall(new Tile(x - 1, y))) b.Box(new Vector3(x - 1 + f, 0, -y - 0.5f), new Vector3(x - 1 + f + thickness, height, -y + 0.5f));
                    if (def.IsWall(new Tile(x, y + 1))) b.Box(new Vector3(x - 0.5f, 0, -y - 1 + f), new Vector3(x + 0.5f, height, -y - 1 + f + thickness));
                    if (def.IsWall(new Tile(x, y - 1))) b.Box(new Vector3(x - 0.5f, 0, -y + 1 - f - thickness), new Vector3(x + 0.5f, height, -y + 1 - f));
                }
            return b.Mesh("Lining");
        }

        /// <summary>바깥 문 앞 돌 계단 한 단: 벽 바깥면에서 depth만큼, 문 칸 폭 width, 높이 height.</summary>
        public static Mesh StepMesh(BuildingDef def, float wallThickness, float height, float depth, float width)
        {
            var b = new MeshBuilder();
            foreach (var (t, yaw) in OuterDoors(def))
            {
                var o = Quaternion.Euler(0, yaw, 0) * Vector3.back;
                var c = new Vector3(t.X, 0, -t.Y) + o * (wallThickness * 0.5f + depth * 0.5f);
                bool alongZ = Mathf.Abs(o.z) > 0.5f; // 남·북 문이면 깊이는 z, 폭은 x
                float hx = alongZ ? width * 0.5f : depth * 0.5f, hz = alongZ ? depth * 0.5f : width * 0.5f;
                b.Box(new Vector3(c.x - hx, 0, c.z - hz), new Vector3(c.x + hx, height, c.z + hz));
            }
            return b.Mesh("Steps");
        }

        /// <summary>
        /// 평지붕(09 9.0.6 시설별 양식): 처마 높이에 덩어리를 덮는 판(두께 thickness, 벽 바깥면까지),
        /// 둘레 난간(벽 두께, 높이 parapet)과 그 위 every 칸마다 솟은 돌(merlon). 판·난간 메시를 돌려준다.
        /// </summary>
        public static (Mesh slab, Mesh parapet) FlatRoofMesh(RectInt block, float eave, float wallThickness, float thickness, float parapet, float merlonHeight, int every)
        {
            var s = new MeshBuilder();
            var p = new MeshBuilder();
            float h = wallThickness * 0.5f;
            float xa = block.xMin, xb = block.xMax - 1, za = -block.yMin, zb = -(block.yMax - 1);
            s.Box(new Vector3(xa - h, eave - thickness, zb - h), new Vector3(xb + h, eave, za + h));
            float top = eave + parapet;
            // 난간 네 변
            p.Box(new Vector3(xa - h, eave, zb - h), new Vector3(xb + h, top, zb + h));
            p.Box(new Vector3(xa - h, eave, za - h), new Vector3(xb + h, top, za + h));
            p.Box(new Vector3(xa - h, eave, zb + h), new Vector3(xa + h, top, za - h));
            p.Box(new Vector3(xb - h, eave, zb + h), new Vector3(xb + h, top, za - h));
            // 솟은 돌: 둘레 칸 중 모서리와 every 칸마다
            if (every > 0 && merlonHeight > 0f)
                foreach (var (x, y) in MerlonTiles(block, every))
                    p.Box(new Vector3(x - h, top, -y - h), new Vector3(x + h, top + merlonHeight, -y + h));
            return (s.Mesh("FlatRoof"), p.Mesh("Parapet"));
        }

        /// <summary>
        /// 모퉁이 탑(09 9.0.6 시설별 양식, 성채): 건물 범위 네 모퉁이 칸을 가운데로 한 변 size 상자를 땅(0)에서 top까지,
        /// 그 위 네 귀에 솟은 돌(size의 1/3, 높이 merlonHeight).
        /// </summary>
        public static Mesh CornerTowerMesh(BuildingDef def, float top, float size, float merlonHeight)
        {
            var b = new MeshBuilder();
            if (def == null || !def.Valid || size <= 0f) return b.Mesh("Towers");
            float h = size * 0.5f, m = size / 3f;
            int x0 = def.Rect[0], y0 = def.Rect[1], x1 = x0 + def.Rect[2] - 1, y1 = y0 + def.Rect[3] - 1;
            foreach (var (x, y) in new[] { (x0, y0), (x1, y0), (x0, y1), (x1, y1) })
            {
                b.Box(new Vector3(x - h, 0, -y - h), new Vector3(x + h, top, -y + h));
                if (merlonHeight > 0f)
                    foreach (var (dx, dz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                    {
                        float cx = x + dx * (h - m * 0.5f), cz = -y + dz * (h - m * 0.5f);
                        b.Box(new Vector3(cx - m * 0.5f, top, cz - m * 0.5f), new Vector3(cx + m * 0.5f, top + merlonHeight, cz + m * 0.5f));
                    }
            }
            return b.Mesh("Towers");
        }

        /// <summary>
        /// 깃발 자리(09 9.0.6, 성채): 첫 바깥 문이 있는 변의 두 모퉁이 칸과 그 문이 보는 방향.
        /// 문이 없으면 남쪽 두 모퉁이.
        /// </summary>
        public static List<(Tile tile, float yaw)> BannerCorners(BuildingDef def)
        {
            var list = new List<(Tile, float)>();
            if (def == null || !def.Valid) return list;
            int x0 = def.Rect[0], y0 = def.Rect[1], x1 = x0 + def.Rect[2] - 1, y1 = y0 + def.Rect[3] - 1;
            var doors = OuterDoors(def);
            float yaw = doors.Count > 0 ? doors[0].yaw : 0f;
            switch ((int)yaw)
            {
                case 180: list.Add((new Tile(x0, y0), yaw)); list.Add((new Tile(x1, y0), yaw)); break;
                case 270: list.Add((new Tile(x1, y0), yaw)); list.Add((new Tile(x1, y1), yaw)); break;
                case 90: list.Add((new Tile(x0, y0), yaw)); list.Add((new Tile(x0, y1), yaw)); break;
                default: list.Add((new Tile(x0, y1), yaw)); list.Add((new Tile(x1, y1), yaw)); break;
            }
            return list;
        }

        /// <summary>솟은 돌 칸: 덩어리 둘레 칸 중 모서리, 그리고 변을 따라 every 칸마다.</summary>
        public static List<(int x, int y)> MerlonTiles(RectInt block, int every)
        {
            var list = new List<(int, int)>();
            if (every <= 0) return list;
            int x0 = block.xMin, x1 = block.xMax - 1, y0 = block.yMin, y1 = block.yMax - 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool border = x == x0 || x == x1 || y == y0 || y == y1;
                    if (!border) continue;
                    bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
                    int along = (y == y0 || y == y1) ? x - x0 : y - y0;
                    if (corner || along % every == 0) list.Add((x, y));
                }
            return list;
        }

        /// <summary>지붕 위 한 점(x, z)의 높이. 덩어리 밖이면 처마 높이.</summary>
        public static float RoofHeightAt(RectInt block, float eave, float pitch, float x, float z)
        {
            float xa = block.xMin, xb = block.xMax - 1, za = -block.yMin, zb = -(block.yMax - 1);
            bool alongX = block.width >= block.height;
            float half = alongX ? (za - zb) * 0.5f : (xb - xa) * 0.5f;
            float d = alongX ? Mathf.Abs(z - (za + zb) * 0.5f) : Mathf.Abs(x - (xa + xb) * 0.5f);
            return eave + Mathf.Max(0, half - d) * pitch;
        }

        /// <summary>바깥 문(테두리 위의 문) 칸과 바깥을 보는 방향(yaw, 모델 정면 = 남쪽 0).</summary>
        public static List<(Tile tile, float yaw)> OuterDoors(BuildingDef def)
        {
            var list = new List<(Tile, float)>();
            if (def == null || !def.Valid) return list;
            foreach (var d in def.Doors)
            {
                if (d == null || d.Length != 2) continue;
                var t = new Tile(d[0], d[1]);
                if (!def.IsBorder(t)) continue;
                list.Add((t, SideYaw(def, t)));
            }
            return list;
        }

        /// <summary>바깥벽 칸이 보는 쪽(남 0, 북 180, 동 270, 서 90).</summary>
        public static float SideYaw(BuildingDef def, Tile t)
        {
            if (t.Y == def.Rect[1] + def.Rect[3] - 1) return 0f;
            if (t.Y == def.Rect[1]) return 180f;
            if (t.X == def.Rect[0] + def.Rect[2] - 1) return 270f;
            return 90f;
        }

        /// <summary>창 칸: 바깥벽 중 모서리·문 옆이 아닌 칸을 변마다 every 칸 간격으로.</summary>
        public static List<(Tile tile, float yaw)> Windows(BuildingDef def, int every)
        {
            var list = new List<(Tile, float)>();
            if (def == null || !def.Valid || every <= 0) return list;
            int x0 = def.Rect[0], y0 = def.Rect[1], x1 = x0 + def.Rect[2] - 1, y1 = y0 + def.Rect[3] - 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var t = new Tile(x, y);
                    if (!def.IsBorder(t) || !def.IsWall(t)) continue;
                    bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
                    if (corner) continue;
                    if (def.IsDoor(new Tile(x + 1, y)) || def.IsDoor(new Tile(x - 1, y)) || def.IsDoor(new Tile(x, y + 1)) || def.IsDoor(new Tile(x, y - 1))) continue;
                    int along = (y == y0 || y == y1) ? x - x0 : y - y0;
                    if (along % every == every / 2) list.Add((t, SideYaw(def, t)));
                }
            return list;
        }

        static void ForWalls(BuildingDef def, Action<int, int> f)
        {
            for (int y = def.Rect[1]; y < def.Rect[1] + def.Rect[3]; y++)
                for (int x = def.Rect[0]; x < def.Rect[0] + def.Rect[2]; x++)
                    if (def.IsWall(new Tile(x, y))) f(x, y);
        }

        // ───────── 물체 만들기 ─────────

        /// <summary>
        /// 조립 건물을 짓는다. spawn = 모델 하나를 부모 밑에 놓는 함수(재질·밤 재질 처리는 부르는 쪽), place = 높이·위치 맞춤.
        /// stoves = 화덕 가구 칸(굴뚝 자리).
        /// </summary>
        public static Result Build(Transform parent, BuildingDef def, Main3DConfig.ModularConfig baseConfig, Main3DConfig.BuildingLook look, Main3DArt art,
            IReadOnlyList<Tile> chimneys, Func<Transform, string, Vector3, float, float, GameObject> place, float wainscot = 0.05f)
        {
            var c = baseConfig.WithLook(look); // 시설별 양식의 치수 덮어쓰기(09 9.0.6)
            var root = new GameObject("Modular_" + def.Place).transform;
            root.SetParent(parent, false);
            var upper = new GameObject("Upper").transform; upper.SetParent(root, false);
            var lower = new GameObject("Lower").transform; lower.SetParent(root, false);

            // 시설별 양식 재질(비면 식당과 같은 기본)
            var matFoundation = art.ModularMat(look?.foundation, art.modularStone);
            var matLow = art.ModularMat(look?.wallLow, art.modularStone);
            var matHigh = art.ModularMat(look?.wallHigh, art.interiorWall);
            var matRoof = art.ModularMat(look?.roof, art.modularRoof);
            var matTimber = art.ModularMat(look?.timber, art.modularWood);

            Add(lower, "Foundation", FoundationMesh(def, c.foundationHeight, c.wallThickness + c.foundationExtra), matFoundation, true);
            Add(lower, "Lining", LiningMesh(def, c.wallThickness, wainscot, c.waistHeight + 0.02f), art.modularWood, false);
            Add(lower, "Steps", StepMesh(def, c.wallThickness + c.foundationExtra, c.stepHeight, c.stepDepth, 1.1f), matFoundation, true);
            Add(lower, "WallsLow", WallMesh(def, c.foundationHeight * 0.5f, c.waistHeight, c.wallThickness), matLow, true);
            var blocks = RoofBlocks(def);
            bool flat = look != null && look.FlatRoof;
            Add(upper, "WallsHigh", WallMesh(def, c.waistHeight, (x, y) => EaveAt(blocks, x, y, c.wallHeight, c.annexDrop), c.wallThickness), matHigh, true);
            // 문 둘레: 문틀 위·옆 구멍을 메운다(바깥 문·칸막이 문 모두)
            float DoorTop(int x, int y) => c.foundationHeight * 0.5f + Mathf.Min(c.doorHeight, EaveAt(blocks, x, y, c.wallHeight, c.annexDrop) - 0.15f);
            var (doorLow, doorHigh, lintel) = DoorSurroundMesh(def, (x, y) => EaveAt(blocks, x, y, c.wallHeight, c.annexDrop), DoorTop,
                c.foundationHeight * 0.5f, c.waistHeight, c.wallThickness, c.doorOpeningHalf, c.lintelHeight);
            Add(lower, "DoorSurroundLow", doorLow, matLow, true);
            Add(upper, "DoorSurroundHigh", doorHigh, matHigh, true);
            Add(upper, "Lintel", lintel, matTimber, true);
            if (c.postEvery > 0)
                Add(upper, "Timber", TimberMesh(def, blocks, c.wallHeight, c.annexDrop, c.postSize, c.postEvery, c.waistHeight), matTimber, true);

            foreach (var block in blocks)
            {
                float eave = c.wallHeight - (block.Annex ? c.annexDrop : 0f);
                if (flat)
                {
                    var (slab, parapet) = FlatRoofMesh(block.Area, eave, c.wallThickness, c.flatRoofThickness, c.parapetHeight, c.merlonHeight, c.merlonEvery);
                    Add(upper, "FlatRoof", slab, matTimber, true); // 지붕 위 걷는 판(나무)
                    Add(upper, "Parapet", parapet, matHigh, true);
                    continue;
                }
                var (roof, gable, _) = RoofMesh(block.Area, eave, c.roofPitch, c.roofOverhang, c.roofUvScale);
                Add(upper, block.Annex ? "RoofAnnex" : "Roof", roof, matRoof, true);
                Add(upper, "Gable", gable, matHigh, true);
                Add(upper, "RoofTrim", RoofTrimMesh(block.Area, eave, c.roofPitch, c.roofOverhang, c.trimSize, c.postSize), matTimber, true);
            }

            if (flat && look.cornerTowers) // 모퉁이 탑은 위 묶음: 열린 실내를 가리지 않게 함께 숨는다
            {
                float towerTop = c.wallHeight + c.parapetHeight + c.towerExtra;
                Add(upper, "Towers", CornerTowerMesh(def, towerTop, c.towerSize, c.merlonHeight), matHigh, true);
                if (!string.IsNullOrEmpty(look.banner))
                    foreach (var (t, yaw) in BannerCorners(def))
                        place(upper, look.banner, new Vector3(t.X, towerTop, -t.Y), yaw, c.bannerHeight);
            }

            string door = look?.door ?? "piece_door", window = look?.window ?? "piece_window";
            bool split = !string.IsNullOrEmpty(look?.doorFrame) && !string.IsNullOrEmpty(look?.doorLeaf);
            var result = new Result { Root = root.gameObject, Upper = upper, Lower = lower };
            foreach (var (t, yaw) in OuterDoors(def))
            {
                var outward = Quaternion.Euler(0, yaw, 0) * Vector3.back * (c.wallThickness * 0.5f);
                float doorH = DoorTop(t.X, t.Y) - c.foundationHeight * 0.5f;
                var doorPos = new Vector3(t.X, c.foundationHeight * 0.5f, -t.Y) + outward * 0.2f;
                if (!split) { if (!string.IsNullOrEmpty(door)) place(upper, door, doorPos, yaw, doorH); }
                else
                {
                    place(upper, look.doorFrame, doorPos, yaw, doorH);
                    var leaf = place(upper, look.doorLeaf, doorPos, yaw, doorH * c.doorLeafScale);
                    if (leaf != null)
                    {
                        // 경첩: 문짝 왼쪽 가장자리(바깥에서 볼 때). 축을 거기 두고 문짝을 그 아래로 옮긴다
                        var bounds = BoundsOf(leaf);
                        var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                        float half = Mathf.Abs(Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(right.x), 0, Mathf.Abs(right.z))));
                        var hinge = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - right * half;
                        var pivot = new GameObject("DoorHinge").transform;
                        pivot.SetParent(upper, true);
                        pivot.SetPositionAndRotation(hinge, Quaternion.Euler(0, yaw, 0));
                        leaf.transform.SetParent(pivot, true);
                        result.Doors.Add(new Door { Tile = t, Center = upper.TransformPoint(new Vector3(t.X, 0, -t.Y)), Pivot = pivot, Closed = pivot.localRotation });
                    }
                }
                var side = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                if (!string.IsNullOrEmpty(look?.sign)) place(upper, look.sign, new Vector3(t.X, c.signHeight, -t.Y) + side * 1.0f + outward * 2.2f, yaw, c.signSize);
                if (!string.IsNullOrEmpty(look?.lantern)) place(upper, look.lantern, new Vector3(t.X, c.lanternHeight, -t.Y) - side * 0.75f + outward * 1.6f, yaw, c.lanternSize);
            }
            foreach (var (t, yaw) in Windows(def, string.IsNullOrEmpty(window) ? 0 : c.windowEvery))
            {
                var outward = Quaternion.Euler(0, yaw, 0) * Vector3.back * (c.wallThickness * 0.5f + 0.02f);
                place(upper, window, new Vector3(t.X, c.windowSill, -t.Y) + outward, yaw, c.windowHeight);
            }
            if (!string.IsNullOrEmpty(look?.chimney))
            {
                foreach (var s in chimneys)
                {
                    var block = blocks.Find(b => s.X >= b.Area.xMin && s.X < b.Area.xMax && s.Y >= b.Area.yMin && s.Y < b.Area.yMax);
                    if (block.Area.width == 0) continue;
                    float eave = c.wallHeight - (block.Annex ? c.annexDrop : 0f);
                    float y = flat ? eave : RoofHeightAt(block.Area, eave, c.roofPitch, s.X, -s.Y);
                    place(upper, look.chimney, new Vector3(s.X, y - 0.4f, -s.Y), 0f, c.chimneyHeight);
                    break; // 굴뚝 하나
                }
            }
            return result;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static void Add(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            if (mat == null) return;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>상자·사각형을 모아 메시 하나로. UV는 월드 투영(1유닛 = 텍스처 한 장).</summary>
        sealed class MeshBuilder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _t = new List<int>();

            public void Box(Vector3 a, Vector3 b)
            {
                Vector3[] c =
                {
                    new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z),
                    new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z),
                };
                int[][] faces = { new[] { 4, 7, 6, 5 }, new[] { 0, 4, 5, 1 }, new[] { 2, 6, 7, 3 }, new[] { 3, 7, 4, 0 }, new[] { 1, 5, 6, 2 } };
                foreach (var f in faces)
                {
                    var n = Vector3.Cross(c[f[1]] - c[f[0]], c[f[2]] - c[f[0]]);
                    int s = _v.Count;
                    foreach (var i in f)
                    {
                        var p = c[i];
                        _v.Add(p);
                        _uv.Add(Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) : Mathf.Abs(n.x) > 0.5f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                    }
                    _t.Add(s); _t.Add(s + 1); _t.Add(s + 2); _t.Add(s); _t.Add(s + 2); _t.Add(s + 3);
                }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int s = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
                _t.Add(s); _t.Add(s + 2); _t.Add(s + 1); _t.Add(s); _t.Add(s + 3); _t.Add(s + 2);
            }

            /// <summary>a에서 b로 가는 각재. side = 폭 방향(대략), w 폭, h 두께, lift = 단면 중심을 위(길이에 수직)로 올리는 양.</summary>
            public void Beam(Vector3 a, Vector3 b, Vector3 side, float w, float h, float lift)
            {
                var dir = (b - a).normalized;
                var sd = Vector3.Cross(Vector3.Cross(dir, side), dir).normalized; // dir에 수직인 폭 방향
                if (sd.sqrMagnitude < 0.5f) sd = side.normalized;
                var up = Vector3.Cross(dir, sd).normalized;
                if (up.y < 0) up = -up;
                a += up * lift; b += up * lift;
                Vector3 W = sd * (w * 0.5f), H = up * (h * 0.5f);
                Vector3[] c =
                {
                    a - W - H, a + W - H, a + W + H, a - W + H,
                    b - W - H, b + W - H, b + W + H, b - W + H,
                };
                int[][] faces = { new[] { 3, 2, 6, 7 }, new[] { 0, 4, 5, 1 }, new[] { 1, 5, 6, 2 }, new[] { 0, 3, 7, 4 }, new[] { 0, 1, 2, 3 }, new[] { 4, 7, 6, 5 } };
                float len = (b - a).magnitude;
                foreach (var f in faces)
                {
                    int s = _v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        var p = c[f[k]];
                        _v.Add(p);
                        _uv.Add(new Vector2(Vector3.Dot(p - a, dir), Vector3.Dot(p - a, sd) + Vector3.Dot(p - a, up)) * 0.5f);
                    }
                    var n = Vector3.Cross(_v[s + 1] - _v[s], _v[s + 2] - _v[s]);
                    var mid = (_v[s] + _v[s + 2]) * 0.5f - (a + b) * 0.5f;
                    if (Vector3.Dot(n, mid) >= 0) { _t.Add(s); _t.Add(s + 1); _t.Add(s + 2); _t.Add(s); _t.Add(s + 2); _t.Add(s + 3); }
                    else { _t.Add(s); _t.Add(s + 2); _t.Add(s + 1); _t.Add(s); _t.Add(s + 3); _t.Add(s + 2); }
                }
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int s = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c);
                _uv.Add(new Vector2(a.x + a.z, a.y)); _uv.Add(new Vector2(b.x + b.z, b.y)); _uv.Add(new Vector2(c.x + c.z, c.y));
                _t.Add(s); _t.Add(s + 2); _t.Add(s + 1);
            }

            public Mesh Mesh(string name, bool doubleSided = false)
            {
                var v = new List<Vector3>(_v);
                var uv = new List<Vector2>(_uv);
                var t = new List<int>(_t);
                if (doubleSided) // 지붕·박공은 얇은 판이라 양면
                {
                    int n = v.Count;
                    v.AddRange(_v); uv.AddRange(_uv);
                    for (int i = 0; i < _t.Count; i += 3) { t.Add(_t[i] + n); t.Add(_t[i + 2] + n); t.Add(_t[i + 1] + n); }
                }
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v);
                m.SetUVs(0, uv);
                m.SetTriangles(t, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
