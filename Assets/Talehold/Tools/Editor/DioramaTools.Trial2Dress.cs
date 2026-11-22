using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Proto.Diorama;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 2차 시험 2b "한 화면을 원안만큼 채우기"(docs/art/scouring-trial-2.md 6절):
    /// 성벽 한 변, 넓힌 밭의 작물 줄, 길가·건물 밑동 소품, 판 모서리 나무, VARCO 등불, 손에 든 도구, 밤 창 발광.
    /// 모델이 없으면 그 항목만 건너뛴다(2a 장면은 그대로 남는다).
    /// </summary>
    public static partial class DioramaTools
    {
        /// <summary>성벽 선(z), 문 자리(x), 동서 끝(x).</summary>
        const float WallZ = 17.4f, WallGateX = 12.3f, WallWest = 0.6f, WallEast = 27.4f;
        const float WallHeight = 2.4f, TowerHeight = 3.8f, GateHalf = 1.5f;

        /// <summary>반환: 밤에만 켜는 점광원(하늘의 Lamps에 더한다).</summary>
        static Light[] BuildDress(Transform world)
        {
            var root = Group(world, "Dress2b");
            var night = new List<Light>
            {
                // 식당 정면 창·문 앞, 대장간 화로: 칠해진 발광만으로는 땅에 빛이 번지지 않는다
                PointLight(root, new Vector3(7.4f, 1.3f, 6.3f), new Color(1f, 0.7f, 0.42f), 3.6f, 1.3f),
                PointLight(root, new Vector3(14.4f, 0.9f, 9.4f), new Color(1f, 0.5f, 0.22f), 3.2f, 1.8f),
            };
            BuildWall(root);
            DressField(world, root);
            DressLamps(world, root);
            DressEdges(root);

            // 판 모서리 나무: 화면 가장자리를 닫아 빈 풀밭을 줄인다(원안의 앞쪽 소나무)
            var trees = new (string rel, Vector2 p, float h)[]
            {
                ("Nature/pine", new Vector2(1.4f, 1.8f), 4.4f), ("Nature/pine", new Vector2(2.9f, 0.6f), 3.6f),
                ("Nature/oak", new Vector2(26.4f, 2.2f), 3.8f), ("Nature/pine", new Vector2(27.2f, 4.4f), 4.0f),
                ("Nature/pine", new Vector2(1.2f, 14.6f), 4.2f), ("Nature/oak", new Vector2(26.6f, 14.8f), 3.6f),
                ("Nature/pine", new Vector2(7.6f, 15.6f), 3.8f), ("Nature/oak", new Vector2(18.4f, 15.4f), 3.4f),
                ("Nature/oak", new Vector2(25.0f, 3.2f), 3.4f), ("Nature/pine", new Vector2(23.4f, 1.0f), 3.6f),
            };
            foreach (var (rel, p, h) in trees)
                if (VarcoModel(rel) != null) PlaceT2(root, rel, new Vector3(p.x, 0, p.y), Hash01((int)(p.x * 10), (int)(p.y * 10), 61) * 360f, h);

            // 생활 소품 묶음(09 9.0.7): 식당 문 앞, 길가 수레, 밭 모퉁이
            var props = new (string rel, Vector3 p, float yaw, float h)[]
            {
                ("Props/cart", new Vector3(10.2f, 0, 3.9f), 70, 1.0f),
                ("Props/barrel", new Vector3(9.3f, 0, 5.2f), 0, 0.85f),
                ("Props/crate", new Vector3(8.6f, 0, 5.0f), 15, 0.6f),
                ("Props/bucket", new Vector3(9.8f, 0, 5.4f), 0, 0.4f),
                ("Props/woodpile", new Vector3(18.4f, 0, 12.9f), 0, 0.85f),
                ("Props/barrel", new Vector3(18.3f, 0, 5.6f), 40, 0.85f),
                ("Props/crate", new Vector3(13.4f, 0, 6.5f), 70, 0.6f),
                ("Props/barrel", new Vector3(2.8f, 0, 6.4f), 0, 0.85f),
                ("Props/woodpile", new Vector3(21.4f, 0, 3.6f), 20, 0.8f),
                ("Nature/rock", new Vector3(20.6f, -0.05f, 2.4f), 40, 0.5f),
                ("Props/crate", new Vector3(22.2f, 0, 4.1f), 60, 0.55f),
            };
            foreach (var (rel, p, yaw, h) in props)
                if (VarcoModel(rel) != null) PlaceT2(root, rel, p, yaw, h);
            return night.ToArray();
        }

        /// <summary>북쪽 성벽 한 변: 모서리·문 양옆에 탑, 사이를 벽 토막으로 잇는다. 길이 지나는 자리는 비운다.</summary>
        static void BuildWall(Transform root)
        {
            if (VarcoModel("Props/wall") == null) return;
            var wall = Group(root, "NorthWall");
            float towerW = 0;
            foreach (var x in new[] { WallWest, WallGateX - GateHalf, WallGateX + GateHalf, WallEast })
            {
                var t = VarcoModel("Props/tower") != null ? PlaceT2(wall, "Props/tower", new Vector3(x, 0, WallZ), 180, TowerHeight) : null;
                if (t != null) towerW = Mathf.Max(towerW, Bounds(t.gameObject).size.x);
            }
            // 벽 모델의 긴 축: VARCO 결과는 긴 쪽이 z인 경우가 있다 → 90° 돌려 긴 쪽을 성벽 선(x)에 맞춘다
            var probe0 = PlaceT2(wall, "Props/wall", new Vector3(WallWest, 0, WallZ), 0, WallHeight);
            var pb = Bounds(probe0.gameObject).size;
            Object.DestroyImmediate(probe0.gameObject);
            bool longZ = pb.z > pb.x;
            float baseYaw = longZ ? 90f : 0f;
            float segLen = Mathf.Max(0.5f, Mathf.Max(pb.x, pb.z) * 0.96f);
            void Run(float x0, float x1)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / segLen));
                float step = (x1 - x0) / n;
                for (int i = 0; i < n; i++)
                {
                    var at = new Vector3(x0 + step * (i + 0.5f), 0, WallZ);
                    var seg = PlaceT2(wall, "Props/wall", at, baseYaw + (i % 2 == 0 ? 180 : 0), WallHeight);
                    // 토막 길이를 구간에 맞춘다: 모델의 긴 축(로컬 x 또는 z)만 살짝 늘리거나 줄인다
                    float k = step / Mathf.Max(0.01f, Bounds(seg.gameObject).size.x) * 1.04f;
                    var ls = seg.localScale;
                    seg.localScale = longZ ? new Vector3(ls.x, ls.y, ls.z * k) : new Vector3(ls.x * k, ls.y, ls.z);
                    seg.position = Vector3.zero;
                    var bb = Bounds(seg.gameObject);
                    seg.position = at + new Vector3(-bb.center.x, -bb.min.y, -bb.center.z);
                }
            }
            float half = towerW * 0.45f;
            Run(WallWest + half, WallGateX - GateHalf - half);
            Run(WallGateX + GateHalf + half, WallEast - half);
        }

        /// <summary>넓힌 밭: 1차 상자 밭을 가리고 VARCO 양배추를 줄지어 심는다. 가론·허수아비 자리는 비운다.</summary>
        static void DressField(Transform world, Transform root)
        {
            if (VarcoModel("Props/cabbage") == null) return;
            var field = world.Find("Field");
            if (field != null) foreach (Transform c in field) c.gameObject.SetActive(false);
            var crops = Group(root, "Crops");
            var keepOut = new[] { new Vector2(20.2f, 9.0f), new Vector2(21.6f, 11.4f) };
            int row = 0;
            for (float x = FieldRect.xMin + 0.45f; x < FieldRect.xMax - 0.2f; x += 0.78f, row++)
                for (float z = FieldRect.yMin + 0.45f; z < FieldRect.yMax - 0.2f; z += 0.62f)
                {
                    var p = new Vector2(x + (Hash01(row, (int)(z * 10), 71) - 0.5f) * 0.12f, z + (row % 2) * 0.31f);
                    if (p.y > FieldRect.yMax - 0.2f) continue;
                    if (keepOut.Any(k => Vector2.Distance(k, p) < 0.75f)) continue;
                    var t = PlaceT2(crops, "Props/cabbage", new Vector3(p.x, 0, p.y), Hash01(row, (int)(z * 10), 72) * 360f, 0.34f + Hash01(row, (int)(z * 10), 73) * 0.1f);
                    foreach (var r in t.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                }
        }

        /// <summary>1차 등불(막대+상자)을 VARCO 등불 기둥으로 바꾸고 빛을 등 높이로 올린다.</summary>
        static void DressLamps(Transform world, Transform root)
        {
            if (VarcoModel("Props/lantern") == null) return;
            var lamps = world.Find("Lamps");
            if (lamps == null) return;
            var poles = new List<Vector3>();
            foreach (Transform c in lamps)
            {
                if (c.name == "Pole") { poles.Add(c.position); c.gameObject.SetActive(false); }
                if (c.name == "Lantern") c.gameObject.SetActive(false);
            }
            foreach (var l in lamps.GetComponentsInChildren<Light>())
                foreach (var p in poles)
                    if (Vector2.Distance(new Vector2(l.transform.position.x, l.transform.position.z), new Vector2(p.x, p.z)) < 0.1f)
                        l.transform.position = new Vector3(p.x, 1.85f, p.z);
            foreach (var p in poles) PlaceT2(root, "Props/lantern", new Vector3(p.x, 0, p.z), 200, 2.1f);
        }

        /// <summary>길가 돌·풀, 건물 밑동 풀·꽃: 경계를 부드럽게 하고 빈 풀밭을 쪼갠다(09 9.0.3 땅).</summary>
        static void DressEdges(Transform root)
        {
            var edge = Group(root, "Edges");
            int i = 0;
            // 길 양옆
            for (int s = 0; s < PathPts.Length - 1; s++)
            {
                Vector2 a = PathPts[s], b = PathPts[s + 1];
                float len = Vector2.Distance(a, b);
                var dir = (b - a) / len;
                var nrm = new Vector2(-dir.y, dir.x);
                for (float d = 0; d < len; d += 0.7f, i++)
                {
                    var c = a + dir * d;
                    if (c.y < -1f || c.y > BoardH + 1f) continue;
                    foreach (var side in new[] { -1f, 1f })
                    {
                        var p = c + nrm * side * (1.0f + Hash01(i, (int)side, 81) * 0.35f);
                        if (Footprints.Any(f => Expand(f, 0.2f).Contains(p)) || Expand(FieldRect, 0.4f).Contains(p)) continue;
                        float r = Hash01(i, (int)side, 82);
                        if (r < 0.18f && VarcoModel("Nature/rock") != null) PlaceT2(edge, "Nature/rock", new Vector3(p.x, -0.04f, p.y), r * 2000f, 0.22f + Hash01(i, (int)side, 83) * 0.18f);
                        else if (r < 0.62f) EdgeScatter(edge, "grass_tall", p, i, 0.9f + Hash01(i, (int)side, 84) * 0.4f);
                        else if (r < 0.72f) EdgeScatter(edge, "flowers", p, i, 1.0f);
                    }
                }
            }
            // 건물·밭 울타리 밑동
            foreach (var f in Footprints.Concat(new[] { Expand(FieldRect, 0.35f) }))
            {
                var g = Expand(f, 0.15f);
                for (float t = 0; t < 1f; t += 0.035f, i++)
                {
                    var p = PerimeterPoint(g, t);
                    if (PolylineDist(PathPts, p) < 1.0f) continue;
                    float r = Hash01(i, 7, 85);
                    if (r < 0.55f) EdgeScatter(edge, "grass_tall", p, i, 0.8f + Hash01(i, 7, 86) * 0.5f);
                    else if (r < 0.68f) EdgeScatter(edge, "flowers", p, i, 1.1f);
                }
            }
        }

        static void EdgeScatter(Transform parent, string id, Vector2 p, int seed, float scaleMul)
        {
            var prefab = ScatterPrefab(id);
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(p.x, 0, p.y);
            go.transform.rotation = Quaternion.Euler(0, Hash01(seed, 3, 87) * 360f, 0);
            go.transform.localScale = Vector3.one * (ScatterScale(id) * scaleMul);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Vector2 PerimeterPoint(Rect r, float t)
        {
            float per = 2 * (r.width + r.height), d = t * per;
            if (d < r.width) return new Vector2(r.xMin + d, r.yMin);
            d -= r.width;
            if (d < r.height) return new Vector2(r.xMax, r.yMin + d);
            d -= r.height;
            if (d < r.width) return new Vector2(r.xMax - d, r.yMax);
            d -= r.width;
            return new Vector2(r.xMin, r.yMax - d);
        }

        /// <summary>주민 손에 도구: 브론 망치, 가론 괭이. 도구 모델은 세운 자세(머리가 위)로 만들었다.</summary>
        static void GiveTools(List<T2Resident> t2)
        {
            foreach (var r in t2)
            {
                string rel = r.Id == "bron" ? "Props/hammer" : r.Id == "garon" ? "Props/hoe" : null;
                if (rel == null || VarcoModel(rel) == null) continue;
                var hand = HandSocket(r, true);
                var lower = r.Animator != null && r.Animator.isHuman ? r.Animator.GetBoneTransform(HumanBodyBones.RightLowerArm) : null;
                if (hand == null || lower == null) continue;
                float length = rel.EndsWith("hoe") ? 1.45f : 0.42f;
                float grip = rel.EndsWith("hoe") ? 0.42f : 0.22f; // 아래에서부터 쥐는 자리 비율
                var tool = PlaceT2(r.Go.transform.parent, rel, Vector3.zero, 0, length);
                // 손잡이는 아래팔과 수직, 가능한 한 위쪽(망치 머리가 위로 들린다)
                var forearm = (hand.position - lower.position).normalized;
                var up = Vector3.ProjectOnPlane(Vector3.up, forearm);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(r.Go.transform.forward, forearm);
                tool.rotation = Quaternion.FromToRotation(Vector3.up, up.normalized) * tool.rotation;
                var b = Bounds(tool.gameObject);
                var gripPoint = Vector3.Lerp(BottomAlong(tool, b, up.normalized, false), BottomAlong(tool, b, up.normalized, true), grip);
                tool.position += hand.position - gripPoint;
                tool.SetParent(hand, true);
                tool.name = "Tool_" + rel.Substring(6);
                Debug.Log($"[Trial2] 도구 {r.Id}: {tool.name} 길이 {Bounds(tool.gameObject).size.magnitude:F2}, 손 {hand.position}");
            }
        }

        /// <summary>도구 경계 상자를 축 방향으로 잰 아래(또는 위) 끝점.</summary>
        static Vector3 BottomAlong(Transform tool, Bounds b, Vector3 axis, bool top)
        {
            float best = top ? float.MinValue : float.MaxValue;
            var pt = b.center;
            foreach (var r in tool.GetComponentsInChildren<MeshFilter>())
                foreach (var v in r.sharedMesh.vertices)
                {
                    var w = r.transform.TransformPoint(v);
                    float d = Vector3.Dot(w, axis);
                    if (top ? d > best : d < best) { best = d; pt = w; }
                }
            // 축 위 한 점: 가운데 선 위로 투영
            return b.center + axis * (Vector3.Dot(pt - b.center, axis));
        }

        /// <summary>모델 폴더에 glow/emission.png가 있으면(docs/art/tools/window_emission.py) 밤 재질을 만들어 하늘이 바꾸게 한다.</summary>
        static DioramaSky.NightSwap[] CollectNightSwaps(Transform world)
        {
            var list = new List<DioramaSky.NightSwap>();
            var night = new Dictionary<Material, Material>();
            foreach (var r in world.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || !m.name.StartsWith("varco_")) continue;
                if (!night.TryGetValue(m, out var n))
                {
                    n = NightMaterial(m);
                    night[m] = n;
                }
                if (n != null) list.Add(new DioramaSky.NightSwap { Renderer = r, Day = m, Night = n });
            }
            Debug.Log($"[Trial2] 밤 창 발광 렌더러 {list.Count}개 ({string.Join(", ", night.Where(kv => kv.Value != null).Select(kv => kv.Key.name))})");
            return list.ToArray();
        }

        static Material NightMaterial(Material day)
        {
            // varco_Buildings_canteen → Assets/Art3D/Trial2/Buildings/canteen/glow/emission.png
            string rel = day.name.Substring("varco_".Length);
            int cut = rel.IndexOf('_');
            if (cut < 0) return null;
            string path = $"{T2Art}/{rel.Substring(0, cut)}/{rel.Substring(cut + 1)}/glow/emission.png";
            var em = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (em == null) return null;
            string matPath = $"{T2Gen}/{day.name}_night.mat";
            AssetDatabase.DeleteAsset(matPath);
            var n = new Material(day) { enableInstancing = true };
            n.EnableKeyword("_EMISSION");
            n.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            n.SetTexture("_EmissionMap", em);
            n.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.55f) * 6f);
            AssetDatabase.CreateAsset(n, matPath);
            return n;
        }
    }
}
