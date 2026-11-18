using System;
using System.Collections.Generic;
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
            public Piece[] pieces;
        }

        public static bool Fits(BuildingDef building, Kit kit)
        {
            if (kit == null || !building.Valid || kit.width != building.Rect[2] || kit.height != building.Rect[3] ||
                kit.width < 6 || kit.height < 8 || building.Partitions?.Count != 0 ||
                building.Doors?.Count != 1 || building.Doors[0]?.Length != 2) return false;
            var door = Tile.From(building.Doors[0]);
            return door.Y == building.Rect[1] + kit.height - 1 &&
                door.X >= building.Rect[0] + 2 && door.X <= building.Rect[0] + kit.width - 3;
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Place(BuildingDef building)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors[0][0];

            for (int x = west; x < east; x++)
            {
                var at = new Tile(x, north);
                yield return (x == west + 2 || x == west + 4 ? "window_x" : "wall_x", at, new Tile(x + 1, north));
            }
            for (int y = north; y < south; y++)
            {
                var at = new Tile(east, y);
                yield return (y == north + 2 || y == north + 5 ? "window_y" : "wall_y", at, new Tile(east, y + 1));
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

            var front = new Tile(west, south);
            yield return ("foundation_corner_front", front, front);
            foreach (var at in new[] { new Tile(west, north), new Tile(east, north), new Tile(east, south),
                new Tile(west + 2, north), new Tile(west + 5, north), new Tile(east, north + 3), new Tile(east, north + 6) })
                yield return ("post", at, at);
            var left = new Tile(door - 1, south);
            var right = new Tile(door + 1, south);
            yield return ("entry_post", left, left);
            yield return ("entry_sign", right, right);
        }

        public static IEnumerable<(string id, Tile at, Tile end)> Exterior(BuildingDef building)
        {
            int west = building.Rect[0], north = building.Rect[1];
            int east = west + building.Rect[2] - 1, south = north + building.Rect[3] - 1;
            int door = building.Doors[0][0];

            for (int y = north; y < south; y++)
                yield return (y == north + 3 || y == north + 5 ? "window_y" : "wall_y",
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
