using System;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.World3D
{
    /// <summary>한 주민의 지금 상태 중 동작 고르기에 필요한 것 (09 9.18.5). 호출하는 쪽이 Sim에서 읽어 채운다.</summary>
    public struct MotionState
    {
        /// <summary>그리지 않는다(사망·탈영·성 밖).</summary>
        public bool Hidden;
        /// <summary>빈사·쓰러짐. DownFor = 쓰러진 뒤 지난 초.</summary>
        public bool Down;
        public float DownFor;
        /// <summary>1회 동작(피격·공격·능력). MomentaryFor = 시작한 뒤 지난 초.</summary>
        public string Momentary;
        public float MomentaryFor;
        /// <summary>상호작용 중이면 이 주민 역할의 동작(시도자 motion · 대상 targetMotion).</summary>
        public string Interaction;
        public bool Walking;
        /// <summary>행동이 정한 걸음(run 등). 없으면 null.</summary>
        public string MoveMotion;
        /// <summary>부상 단계(InjuryLevel 값).</summary>
        public int Injury;
        /// <summary>특성의 걸음(gait). 없으면 null.</summary>
        public string Gait;
        /// <summary>지금 행동의 동작(ActionMotion으로 푼 값).</summary>
        public string Action;
        /// <summary>감정 ID (03 3.9).</summary>
        public string Emotion;
    }

    /// <summary>
    /// 주민 동작 고르기 (09 9.18.5). 순수 함수라 씬 없이 시험한다.
    /// has(동작 ID)는 그 인물의 시트에 그 동작의 칸이 있는지(그림이 있는 동작만 묻는다).
    /// </summary>
    public static class MotionPlan
    {
        /// <summary>그릴 동작 ID. 숨기면 null. 고른 동작의 칸이 없으면 fallback을 따라 내려간다.</summary>
        public static string Choose(in MotionState s, MotionsDef m, Func<string, bool> has)
        {
            if (s.Hidden) return null;
            var d = m.Defaults;
            string pick;
            if (s.Down) pick = s.DownFor < Duration(m.Motion(d.Down), m) ? d.Down : d.Lying;
            else if (s.Momentary != null && s.MomentaryFor < Duration(m.Motion(s.Momentary), m)) pick = s.Momentary;
            else if (s.Interaction != null) pick = s.Interaction;
            else if (s.Walking) pick = s.MoveMotion ?? s.Gait ?? (s.Injury >= m.InjuredWalkFrom ? d.InjuredWalk : d.Walk);
            else if (s.Action != null) pick = s.Action;
            else pick = s.Emotion != null && m.EmotionIdles.TryGetValue(s.Emotion, out var e) ? e : d.Idle;
            return Resolve(pick, m, has);
        }

        /// <summary>칸이 있는 동작까지 fallback을 따라간다. 끝은 defaults.idle.</summary>
        public static string Resolve(string id, MotionsDef m, Func<string, bool> has)
        {
            for (int guard = 0; id != null && guard <= m.Motions.Count; guard++)
            {
                var def = m.Motion(id);
                if (def == null) break;
                if (has(Drawn(def, m).Id)) return id;
                id = def.Fallback;
            }
            return m.Defaults.Idle;
        }

        /// <summary>칸을 가진 동작: like면 그 대상.</summary>
        public static MotionDef Drawn(MotionDef d, MotionsDef m) => d.Like != null ? m.Motion(d.Like) ?? d : d;

        /// <summary>한 번 재생 길이(초). 없는 동작은 0.</summary>
        public static float Duration(MotionDef d, MotionsDef m)
        {
            if (d == null) return 0f;
            var cells = Drawn(d, m);
            float fps = cells.Fps * d.FpsMul;
            return fps > 0f ? cells.Frames / fps : 0f;
        }

        /// <summary>칸 번호(0부터). 반복은 time으로 돌고, 1회는 시작한 뒤 since초로 마지막 칸에서 멈춘다.</summary>
        public static int Frame(MotionDef d, MotionsDef m, float time, float since)
        {
            var cells = Drawn(d, m);
            int n = Mathf.Max(1, cells.Frames);
            float fps = cells.Fps * d.FpsMul;
            if (d.Loop) return Mathf.FloorToInt(Mathf.Repeat(time * fps, n));
            return Mathf.Clamp(Mathf.FloorToInt(since * fps), 0, n - 1);
        }

        /// <summary>그릴 칸: 시트 이름, 줄, 칸. 뒤를 보는데 뒤 줄이 없으면 앞 줄.</summary>
        public static (string sheet, int row, int col) Cell(MotionDef d, MotionsDef m, bool back, int frame)
        {
            var cells = Drawn(d, m);
            var c = back && cells.Back != null ? cells.Back : cells.Front;
            return (cells.Sheet, c.Row, c.Col + Mathf.Clamp(frame, 0, Mathf.Max(1, cells.Frames) - 1));
        }

        /// <summary>뒤 줄이 그려진 동작인가(앞만 그린 동작은 뒤를 볼 때도 앞 줄, 9.18.1).</summary>
        public static bool HasBack(MotionDef d, MotionsDef m) => Drawn(d, m).Back != null;

        /// <summary>맞는 칸이 hitTime에 오도록 하는 시작 시각.</summary>
        public static float StartForHit(MotionDef d, MotionsDef m, float hitTime)
        {
            var cells = Drawn(d, m);
            float fps = cells.Fps * d.FpsMul;
            return d.HitFrame < 0 || fps <= 0f ? hitTime : hitTime - (d.HitFrame + 0.5f) / fps;
        }

        // ---------- 연결 (09 9.18.3) ----------

        /// <summary>행동의 동작: motionFrom이 있으면 직무·훈련 기술에서, 아니면 motion.</summary>
        public static string ActionMotion(ActionDef a, JobDef job, SkillDef trainSkill)
        {
            if (a == null) return null;
            switch (a.MotionFrom)
            {
                case MotionSources.Job: return job?.WorkMotion;
                case MotionSources.TrainSkill: return trainSkill?.TrainMotion;
                default: return a.Motion;
            }
        }

        public static string InteractionMotion(InteractionDef x, bool initiator) => x == null ? null : initiator ? x.Motion : x.TargetMotion;
    }
}
