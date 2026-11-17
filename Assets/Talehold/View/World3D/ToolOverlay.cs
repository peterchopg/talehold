using Talehold.Data;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 도구·무기 얹기의 계산 (09 9.18.11 구현 규칙 단계 ②). 순수 함수: 그리기는 ResidentSprites3D가 한다.
    /// 칸 픽셀 좌표는 왼쪽 위 원점, 화면 좌표는 발 위치(칸 아래 가운데) 기준.
    /// </summary>
    public static class ToolOverlay
    {
        /// <summary>그 동작에 얹을 도구. 동작에 tool이 없거나, 맨손이거나, 각도 그림 3장이 없으면 null.</summary>
        public static ToolDef ToolFor(MotionDef motion, string weaponId, GameData data)
        {
            if (motion?.Tool == null || data?.Tools == null) return null;
            string id = motion.Tool == ToolSlots.Weapon ? weaponId : motion.Tool;
            if (id == null || id == data.Weapons?.DefaultWeapon) return null;
            var tool = data.Tools.Tool(id);
            return tool != null && tool.Angles.Count == 3 ? tool : null;
        }

        /// <summary>생활에서 든 무기: 원형의 대표 무기, 없으면 기본 무기.</summary>
        public static string WeaponOf(string archetypeId, GameData data)
        {
            var gear = data.Archetypes.Find(a => a.Id == archetypeId)?.DefaultGear;
            return gear != null && gear.TryGetValue("weapon", out var w) ? w : data.Weapons?.DefaultWeapon;
        }

        /// <summary>손 픽셀의 가운데가 놓이는 화면 점. 뒤집으면 칸 가운데를 축으로 거울.</summary>
        public static Vector2 HandWorld(Vector2 feet, int[] hand, bool flip, int cellW, int cellH, float unit)
        {
            float dx = (hand[0] + 0.5f - cellW / 2f) * unit;
            return new Vector2(feet.x + (flip ? -dx : dx), feet.y + (cellH - hand[1] - 0.5f) * unit);
        }

        /// <summary>도구 그림(기준점 왼쪽 위)의 놓는 점: 쥐는 점이 손의 화면 점에 오게. 뒤집으면 기준점을 축으로 거울.</summary>
        public static Vector2 ToolPivot(Vector2 handWorld, int[] grip, bool flip, float unit)
        {
            float dx = (grip[0] + 0.5f) * unit;
            return new Vector2(handWorld.x - (flip ? -dx : dx), handWorld.y + (grip[1] + 0.5f) * unit);
        }

        /// <summary>주먹 영역의 칸 안 화면 비율 (u0, u1, v0, v1): u는 화면 왼쪽→오른쪽, v는 아래→위. 몸 판의 UV와 같은 방식.</summary>
        public static Vector4 FistLocal(int[] fist, bool flip, int cellW, int cellH)
        {
            float u0 = flip ? (cellW - fist[0] - fist[2]) / (float)cellW : fist[0] / (float)cellW;
            float u1 = u0 + fist[2] / (float)cellW;
            float v0 = 1f - (fist[1] + fist[3]) / (float)cellH;
            float v1 = 1f - fist[1] / (float)cellH;
            return new Vector4(u0, u1, v0, v1);
        }

        /// <summary>그림 이름: toolSet이 있으면 사본 이름이 먼저.</summary>
        public static string SpriteName(ToolAngleDef angle, string toolSet, bool variant) =>
            variant && !string.IsNullOrEmpty(toolSet) ? angle.Sprite + "_" + toolSet : angle.Sprite;
    }
}
