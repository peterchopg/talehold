using Talehold.Data;
using Talehold.Sim.Characters;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>
    /// 주민 도트 시트에서 그릴 칸 고르기 (09 9.17 2단계). 순수 함수라 씬 없이 시험한다.
    /// 시트(09 9.14): 줄 0 앞 3/4, 줄 1 뒤 3/4. 칸 0·1 대기, 2~5 걷기, 6 앉기, 7 눕기.
    /// </summary>
    public static class ResidentPose
    {
        public const int IdleCol = 0, WalkCol = 2, SitCol = 6, LieCol = 7;

        public static bool Sits(Activity a) => a == Activity.Eating || a == Activity.Resting || a == Activity.Socializing;

        /// <summary>그릴 칸. time은 View 시간(초), 주민마다 어긋나게 더한 값.</summary>
        public static int Column(Activity activity, bool walking, bool down, float time, World3dResidents r)
        {
            if (down || activity == Activity.Sleeping) return LieCol;
            if (walking) return WalkCol + Mathf.FloorToInt(Mathf.Repeat(time * r.WalkFps, 4f));
            if (Sits(activity)) return SitCol;
            return IdleCol + Mathf.FloorToInt(Mathf.Repeat(time * r.IdleFps, 2f));
        }

        /// <summary>보는 방향(월드 바닥 평면) → 줄(앞 0·뒤 1)과 좌우 뒤집기. 카메라 방위 yaw(도).</summary>
        public static (int row, bool flip) Facing(Vector3 dir, float yaw)
        {
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var toCam = -(rot * Vector3.forward);
            var camRight = rot * Vector3.right;
            dir.y = 0f;
            bool front = Vector3.Dot(dir, toCam) > -0.01f;
            bool right = Vector3.Dot(dir, camRight) >= 0f;
            return (front ? 0 : 1, !right);
        }

        /// <summary>재질 UV(타일링, 오프셋): 시트 칸 (row, col), 뒤집으면 가로 타일링을 음수로.</summary>
        public static (Vector2 scale, Vector2 offset) Uv(int row, int col, bool flip, World3dResidents r)
        => Uv(row, col, flip, r.Columns, r.Rows);

        public static (Vector2 scale, Vector2 offset) Uv(int row, int col, bool flip, int columns, int rows)
        {
            float w = 1f / columns, h = 1f / rows;
            float u0 = col * w, v0 = 1f - (row + 1) * h; // 텍스처 v는 아래가 0, 시트 줄 0은 맨 위
            return flip ? (new Vector2(-w, h), new Vector2(u0 + w, v0)) : (new Vector2(w, h), new Vector2(u0, v0));
        }

        /// <summary>판 크기(유닛): 칸 px × unitsPerTexel, 세로는 내려다보는 각도만큼 키운다.</summary>
        public static Vector2 QuadSize(World3dBalance b) =>
            new Vector2(b.Residents.CellW * b.UnitsPerTexel, b.Residents.CellH * b.UnitsPerTexel / Mathf.Cos(b.Pitch * Mathf.Deg2Rad));
    }
}
