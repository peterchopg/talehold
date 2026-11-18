using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using UnityEngine;
using Tile = Talehold.Data.Tile;

namespace Talehold.View.World3D
{
    /// <summary>높은 뒤벽, 낮은 앞 기단, 남쪽 문 하나를 가진 열린 직사각형 건물의 배치.</summary>
    public static class BuildingKit2D
    {
        [Serializable]
        public sealed class Piece
        {
            public string id;
            public int anchorX;
            public int anchorY;
        }

        [Serializable]
        public sealed class Kit
        {
            public int width;
            public int height;
            public int foundationDrop;
            public int annexWidth;
            public int extendedHeight;
            public Piece[] pieces;
        }

        public static bool Fits(BuildingDef building, Kit kit)
        {
            if (kit == null || !building.Valid ||
                kit.width < 6 || kit.height < 8 || building.Partitions == null ||
                building.Doors == null || building.Doors.Any(door => door == null || door.Length != 2)) return false;

            if (building.Rect[3] != kit.height && !(HasAnnex(building, kit) && IsExtended(building, kit)))
                return false;

            int west = building.Rect[0], north = building.Rect[1], south = north + building.Rect[3] - 1;
            var entrances = building.Doors.Where(door => door[1] == south).ToArray();
            if (entrances.Length != 1 || entrances[0][0] < west + 2 || entrances[0][0] > west + kit.width - 3)
                return false;

            if (building.Rect[2] == kit.width)
                return building.Partitions.Count == 0 && building.Doors.Count == 1;
            if (!HasAnnex(building, kit) || building.Partitions.Count != 1 || building.Doors.Count != 2)
                return false;

            int seam = west + kit.width - 1;
            var partition = building.Partitions[0];
            int last = north + kit.height - 2;
            if (partition == null || partition.Length != 4 || partition[0] != seam || partition[2] != seam ||
                partition[1] != north + 1 || partition[3] > last) return false;

            bool extended = IsExtended(building, kit);
            return building.Doors.Any(door => door[0] == seam && door[1] > partition[1] &&
                (extended ? door[1] == partition[3] : door[1] < partition[3] && partition[3] == last));
        }

        public static bool HasAnnex(BuildingDef building, Kit kit) =>
            kit.annexWidth > 1 && building.Rect[2] == kit.width + kit.annexWidth - 1;

        public static bool IsExtended(BuildingDef building, Kit kit) =>
            kit.extendedHeight > kit.height && building.Rect[3] == kit.extendedHeight;

        public static IEnumerable<(string id, Tile at, Tile end)> Place(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors.First(d => d[1] == south)[0];

            for (int x = west; x < east; x++)
            {
                var at = new Tile(x, north);
                bool window = x == west + 2 || x == west + 4 || x == west + kit.width + 1;
                yield return (window ? "window_x" : "wall_x", at, new Tile(x + 1, north));
            }
            for (int y = north; y < south; y++)
            {
                var at = new Tile(east, y);
                bool window = y == north + 2 || y == north + 5 ||
                    (IsExtended(building, kit) && y == south - 2);
                yield return (window ? "window_y" : "wall_y", at, new Tile(east, y + 1));
            }

            for (int x = west + 1; x < east; x++)
            {
                var at = new Tile(x, south);
                string id = x == door - 1 || x == door ? "foundation_threshold_south" : "foundation_x";
                yield return (id, at, new Tile(x + 1, south));
            }
            for (int y = north; y < south - 1; y++)
            {
                var at = new Tile(west, y);
                yield return ("foundation_y", at, new Tile(west, y + 1));
            }

            if (HasAnnex(building, kit))
            {
                int seam = west + kit.width - 1;
                var joint = new Tile(seam, north);
                yield return ("post", joint, joint);
                foreach (var (at, end) in World2dPlan.WallEdges(building))
                    if (at.X == seam && end.X == seam &&
                        building.OnVerticalPartition(at) && building.OnVerticalPartition(end))
                        yield return ("partition_y", at, end);
            }

            var front = new Tile(west, south);
            yield return ("foundation_corner_front", front, front);
            foreach (var at in new[] { new Tile(west, north), new Tile(east, north), new Tile(east, south),
                new Tile(west + 2, north), new Tile(west + 5, north), new Tile(east, north + 3), new Tile(east, north + 6) })
                yield return ("post", at, at);
            if (IsExtended(building, kit))
            {
                var extensionJoint = new Tile(east, north + kit.height - 1);
                yield return ("post", extensionJoint, extensionJoint);
            }
            var left = new Tile(door - 1, south);
            var right = new Tile(door + 1, south);
            yield return ("entry_post", left, left);
            yield return ("entry_sign", right, right);
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Exterior(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors.First(d => d[1] == south)[0];

            for (int y = north; y < south; y++)
                yield return (y == north + 3 || y == north + 5 ||
                    (IsExtended(building, kit) && y == south - 2) ? "window_y" : "wall_y",
                    new Tile(west, y), new Tile(west, y + 1));
            for (int x = west; x < east; x++)
            {
                if (x == door) continue;
                if (x == door - 1)
                    yield return ("doorway", new Tile(x, south), new Tile(x + 2, south));
                else
                    yield return (x == west + 1 || x == east - 2 ? "window_x" : "wall_x",
                        new Tile(x, south), new Tile(x + 1, south));
            }
        }

        public static Vector2 PivotOffset(Sprite sprite, Piece piece) => new Vector2(
            sprite.pivot.x - piece.anchorX, sprite.pivot.y - (sprite.rect.height - piece.anchorY))
            / World2dPlan.PixelsPerUnit;
    }
}
