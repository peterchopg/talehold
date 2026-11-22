using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>view3d.json(09 9.0.12): 시설→외관, 동작→클립, 종족→모델, 키, 카메라 수치.</summary>
    [Serializable]
    public sealed class Main3DConfig
    {
        [Serializable] public sealed class Pair { public string key; public string value; }
        [Serializable] public sealed class NumPair { public string key; public float value; }
        [Serializable]
        public sealed class CameraConfig
        {
            public float fov = 30, pitchNear = 32, pitchDefault = 40, pitchFar = 52;
            public float distNear = 9, distDefault = 24, distFar = 60;
            public float zoomStep = 0.12f, zoomLerp = 10f, rotateSpeed = 90f, panSpeed = 0.9f;
        }

        /// <summary>맵 소품 종류 → 모델 후보(좌표 해시로 고름), 높이, 그림자, 울타리처럼 방향을 따를지.</summary>
        [Serializable]
        public sealed class PropRule
        {
            public string kind;
            public string[] models = new string[0];
            public float height = 1f;
            public bool shadows = true;
            public bool alongDir;
        }

        public PropRule[] props = new PropRule[0];
        public PropRule PropOf(string kind)
        {
            foreach (var p in props) if (p.kind == kind) return p;
            return null;
        }

        public Pair[] facades = new Pair[0];
        public string defaultFacade = "canteen";
        public Pair[] clips = new Pair[0];
        public string defaultClip = "Idle_A";
        /// <summary>걷기·뛰기 클립을 가져올 VARCO 주민 모델 ID(그 FBX의 Take 001).</summary>
        public string walkSource = "mira";
        /// <summary>뛰기 = 같은 걷기를 이 배속으로.</summary>
        public float runSpeed = 1.6f;
        /// <summary>모델 앞 방향 보정(도). Humanoid 가져오기 뒤 -Z를 보고 서므로 180.</summary>
        public float modelYaw = 180f;
        public Pair[] species = new Pair[0];
        public string defaultModel = "mira";
        public NumPair[] heights = new NumPair[0];
        public float defaultHeight = 1.7f;
        public int forestMargin = 12;
        public CameraConfig camera = new CameraConfig();
        public float pickRadius = 40f;
        /// <summary>HUD 팔레트 덮어쓰기(UiTheme 색 이름 → 16진).</summary>
        public Pair[] uiTheme = new Pair[0];
        public float headHeight = 2f;

        Dictionary<string, string> _facades, _clips, _species;
        Dictionary<string, float> _heights;

        public IReadOnlyDictionary<string, string> Facades => _facades ??= ToMap(facades);
        public IReadOnlyDictionary<string, string> Clips => _clips ??= ToMap(clips);
        public IReadOnlyDictionary<string, string> Species => _species ??= ToMap(species);
        public float HeightOf(string archetype)
        {
            if (_heights == null)
            {
                _heights = new Dictionary<string, float>();
                foreach (var h in heights) _heights[h.key] = h.value;
            }
            return archetype != null && _heights.TryGetValue(archetype, out var v) ? v : defaultHeight;
        }

        static Dictionary<string, string> ToMap(Pair[] pairs)
        {
            var d = new Dictionary<string, string>();
            foreach (var p in pairs) d[p.key] = p.value;
            return d;
        }

        public static Main3DConfig Parse(string json) => JsonUtility.FromJson<Main3DConfig>(json);

        public static Main3DConfig Load()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json");
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Main3DConfig();
        }
    }
}
