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
            public string sprite;
        }

        [Serializable]
        public sealed class Kit
        {
            public int width;
            public int height;
            public int foundationDrop;
            public int annexWidth;
            public int extendedHeight;
            public bool annexWest;
            public bool frontRails;
            public string porchFloor;
            public Piece[] pieces;
        }

        public static bool Fits(BuildingDef building, Kit kit)
        {
            if (kit == null || !building.Valid ||
                kit.width < 6 || kit.height < 8 || building.Partitions == null ||
                building.Doors == null || building.Doors.Any(door => door == null || door.Length != 2)) return false;

            bool annex = HasAnnex(building, kit);
            bool extended = IsExtended(building, kit);
            if ((!annex && building.Rect[2] != kit.width) ||
                (building.Rect[3] != kit.height && !(annex && extended)))
                return false;

            int west = building.Rect[0], north = building.Rect[1], south = north + building.Rect[3] - 1;
            int hall = HallX(building, kit);
            var entrances = building.Doors.Where(door => door[1] == south).ToArray();
            if (entrances.Length != 1 || entrances[0][0] < hall + 2 || entrances[0][0] > hall + kit.width - 3)
                return false;

            if (!annex || (extended && building.Partitions.Count == 0))
                return building.Partitions.Count == 0 && building.Doors.Count == 1;
            if (building.Partitions.Count != 1 || building.Doors.Count != 2)
                return false;

            int seam = kit.annexWest ? hall : west + kit.width - 1;
            var partition = building.Partitions[0];
            int last = north + kit.height - 2;
            if (partition == null || partition.Length != 4 || partition[0] != seam || partition[2] != seam ||
                partition[1] != north + 1 || partition[3] != last) return false;

            return building.Doors.Any(door => door[0] == seam && door[1] > partition[1] &&
                door[1] < partition[3]);
        }

        public static bool HasAnnex(BuildingDef building, Kit kit) =>
            kit.annexWidth > 1 && building.Rect[2] == kit.width + kit.annexWidth - 1;

        public static bool IsExtended(BuildingDef building, Kit kit) =>
            kit.extendedHeight > kit.height && building.Rect[3] == kit.extendedHeight;

        public static int HallX(BuildingDef building, Kit kit) =>
            building.Rect[0] + (kit.annexWest && HasAnnex(building, kit) ? kit.annexWidth - 1 : 0);

        public static bool HasPorch(BuildingDef building, Kit kit) =>
            IsExtended(building, kit) && !string.IsNullOrEmpty(kit.porchFloor);

        public static int RoofFront(BuildingDef building, Kit kit) =>
            building.Rect[1] + (HasPorch(building, kit) ? kit.height : building.Rect[3]) - 1;

        public static IEnumerable<(string id, Tile at, Tile end)> Roofs(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int hall = HallX(building, kit), front = RoofFront(building, kit);
            string suffix = IsExtended(building, kit) && !HasPorch(building, kit) ? "_extended" : "";
            if (HasAnnex(building, kit))
            {
                int x = kit.annexWest ? west : hall + kit.width - 1;
                yield return ("roof_annex" + suffix, new Tile(x, north), new Tile(x, front));
            }
            yield return ("roof" + suffix, new Tile(hall, north), new Tile(hall, front));
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Place(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors.First(d => d[1] == south)[0];
            int hall = HallX(building, kit);
            int roofFront = RoofFront(building, kit);
            bool porch = HasPorch(building, kit);

            for (int x = west; x < east; x++)
            {
                var at = new Tile(x, north);
                bool window = x == hall + 2 || x == hall + 4 ||
                    (kit.annexWest ? x == hall - 2 : x == west + kit.width + 1);
                yield return (window ? "window_x" : "wall_x", at, new Tile(x + 1, north));
            }
            for (int y = north; y < roofFront; y++)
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
                int seam = kit.annexWest ? hall : west + kit.width - 1;
                var joint = new Tile(seam, north);
                yield return ("post", joint, joint);
                foreach (var (at, end) in World2dPlan.WallEdges(building))
                    if (at.X == seam && end.X == seam &&
                        building.OnVerticalPartition(at) && building.OnVerticalPartition(end))
                        yield return ("partition_y", at, end);
            }

            var front = new Tile(west, south);
            yield return ("foundation_corner_front", front, front);
            foreach (var at in new[] { new Tile(west, north), new Tile(east, north), new Tile(east, roofFront),
                new Tile(hall + 2, north), new Tile(hall + 5, north), new Tile(east, north + 3), new Tile(east, north + 6) })
                yield return ("post", at, at);
            if (IsExtended(building, kit) && !porch)
            {
                var extensionJoint = new Tile(east, north + kit.height - 1);
                yield return ("post", extensionJoint, extensionJoint);
            }
            var left = new Tile(door - 1, south);
            var right = new Tile(door + 1, south);
            yield return ("entry_post", left, left);
            yield return ("entry_sign", right, right);
            if (porch)
            {
                foreach (var rail in Rails(building, kit)) yield return rail;
                for (int y = roofFront; y < south; y++)
                    yield return ("rail_y", new Tile(east, y), new Tile(east, y + 1));
                var westPost = new Tile(west, south);
                var eastPost = new Tile(east, south);
                yield return ("entry_post", westPost, westPost);
                yield return ("entry_post", eastPost, eastPost);
            }
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Rails(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], south = building.Rect[1] + building.Rect[3] - 1;
            int start = HasPorch(building, kit) ? RoofFront(building, kit) : building.Rect[1];
            int door = building.Doors.First(d => d[1] == south)[0];
            for (int y = start; y < south; y++)
                yield return ("rail_y", new Tile(west, y), new Tile(west, y + 1));
            for (int x = west; x < west + building.Rect[2] - 1; x++)
                if (x != door - 1 && x != door)
                    yield return ("rail_x", new Tile(x, south), new Tile(x + 1, south));
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Exterior(BuildingDef building, Kit kit)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors.First(d => d[1] == south)[0];

            int roofFront = RoofFront(building, kit);
            for (int y = north; y < roofFront; y++)
                yield return (y == north + 3 || y == north + 5 ||
                    (IsExtended(building, kit) && y == south - 2) ? "window_y" : "wall_y",
                    new Tile(west, y), new Tile(west, y + 1));
            if (HasPorch(building, kit))
            {
                // The terrace table sits at the canopy line. Leave the frontage open below the beam.
                for (int x = west; x < east; x++)
                    yield return ("porch_beam_x", new Tile(x, roofFront), new Tile(x + 1, roofFront));
                var corner = new Tile(west, roofFront);
                var joint = new Tile(HallX(building, kit), roofFront);
                yield return ("post", corner, corner);
                yield return ("post", joint, joint);
                yield break;
            }
            for (int x = west; x < east; x++)
            {
                if (x == door) continue;
                if (x == door - 1)
                    yield return ("doorway", new Tile(x, roofFront), new Tile(x + 2, roofFront));
                else
                    yield return (x == west + 1 || x == east - 2 || (kit.annexWest && x == west + 2) ? "window_x" : "wall_x",
                        new Tile(x, roofFront), new Tile(x + 1, roofFront));
            }
        }

        public static Vector2 PivotOffset(Sprite sprite, Piece piece) => new Vector2(
            sprite.pivot.x - piece.anchorX, sprite.pivot.y - (sprite.rect.height - piece.anchorY))
            / World2dPlan.PixelsPerUnit;
    }
}
