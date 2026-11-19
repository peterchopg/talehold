using System;
using System.Collections.Generic;
using UnityEngine;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 디오라마 시험 수치(diorama.json). 시험장 전용이라 게임 데이터(balance.json)와 따로 둔다.
    /// 시험이 합격하면 camera·cutaway는 balance.json view3d로, motions는 motions.json 3D 열로 옮긴다(보고서 제안).
    /// </summary>
    [Serializable]
    public sealed class DioramaData
    {
        public CameraData camera = new CameraData();
        public CutawayData cutaway = new CutawayData();
        public ScaleData scale = new ScaleData();
        public float walkSpeed = 1.25f;
        public float turnSpeed = 540f;
        public float crossFade = 0.2f;
        public SeatData seat = new SeatData();
        public List<MotionData> motions = new List<MotionData>();
        public List<DebugKeyData> debugKeys = new List<DebugKeyData>();
        public List<ResidentData> residents = new List<ResidentData>();
        public TimeData time = new TimeData();
        public PerfData perf = new PerfData();

        public static DioramaData Parse(string json) => JsonUtility.FromJson<DioramaData>(json);

        public MotionData Motion(string id)
        {
            for (int i = 0; i < motions.Count; i++)
                if (motions[i].id == id) return motions[i];
            return null;
        }
    }

    [Serializable] public sealed class CameraData
    {
        public float fov = 30, pitchNear = 40, pitchDefault = 50, pitchFar = 60;
        public float distNear = 9, distDefault = 22, distFar = 46;
        public float detentPull = 0.6f, zoomStep = 0.12f, zoomLerp = 10f;
        public float rotateSpeed = 90f, dragRotateSpeed = 0.25f, panSpeed = 0.9f;
        public bool edgePan;
    }

    [Serializable] public sealed class CutawayData
    {
        public float wallHeight = 1.7f, waistHeight = 0.55f, facingDot = 0.2f;
        public float roofOpenDistance = 14f, roofFadeSpeed = 4f, roofLift = 0.6f, wallLerp = 8f;
    }

    [Serializable] public sealed class ScaleData
    {
        public float character = 0.72f, restaurant = 0.5f, furniture = 0.5f, medieval = 2.4f, forest = 0.85f;
    }

    [Serializable] public sealed class SeatData { public float up, back = -0.18f; }

    /// <summary>동작 한 줄: base(온몸) 또는 arms(상체 겹침) 층의 클립 하나.</summary>
    [Serializable] public sealed class MotionData { public string id, layer, clip, label; }

    [Serializable] public sealed class DebugKeyData { public string key, @base, arms; }

    [Serializable] public sealed class ResidentData
    {
        public string id, name, body, texture, personalColor, hat, tool;
        public string[] hide = Array.Empty<string>();
        public float[] scale = { 1, 1, 1 };
    }

    [Serializable] public sealed class TimeData { public float start = 15.5f, lampsOn = 18f, lampsOff = 6f, speed; }

    [Serializable] public sealed class PerfData { public int residents = 16, enemies = 30; public float warmup = 3, measure = 10; }
}
