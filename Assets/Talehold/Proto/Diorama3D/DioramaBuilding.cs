using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 벽·지붕 걷기(09 9.0.2). 벽 칸마다 바깥 방향을 두고 카메라 쪽을 향한 벽만 허리 높이로 낮춘다.
    /// 지붕은 카메라가 가까이 있거나 마우스가 건물 위에 있으면 흐려지며 들려 걷힌다. 돌려도 같은 규칙이다.
    /// </summary>
    public sealed class DioramaBuilding : MonoBehaviour
    {
        [Serializable]
        public sealed class Wall
        {
            public Transform root;
            public Vector3 outward;
        }

        public string Id;
        public Rect Footprint;
        public List<Wall> Walls = new List<Wall>();
        public Transform Roof;
        public Renderer[] RoofRenderers = Array.Empty<Renderer>();
        public Material RoofOpaque, RoofFade;
        public GameObject[] NightLights = Array.Empty<GameObject>();

        /// <summary>강제로 열기(R 키·스냅샷). null이면 자동 규칙.</summary>
        public bool? ForceOpen;
        public bool Hovered;
        public float RoofAlpha = 1f;

        DioramaCamera _cam;
        CutawayData _cfg = new CutawayData();
        MaterialPropertyBlock _mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public void Init(DioramaCamera cam, CutawayData cfg) { _cam = cam; _cfg = cfg; }

        void LateUpdate() { Tick(Time.unscaledDeltaTime); }

        /// <summary>dt가 크면(스냅샷) 바로 목표 상태로 간다.</summary>
        public void Tick(float dt)
        {
            if (_cam == null) return;
            var fwd = _cam.FlatForward;
            float wallK = 1f - Mathf.Exp(-_cfg.wallLerp * dt);
            float low = _cfg.waistHeight / _cfg.wallHeight;
            for (int i = 0; i < Walls.Count; i++)
            {
                var w = Walls[i];
                if (w.root == null) continue;
                // 바깥 방향이 카메라를 향하면(카메라 앞 방향과 반대) 낮춘다
                bool facing = Vector3.Dot(w.outward, fwd) < -_cfg.facingDot;
                var s = w.root.localScale;
                s.y = Mathf.Lerp(s.y, facing ? low : 1f, wallK);
                w.root.localScale = s;
            }

            Hovered = false;
            var mouse = Mouse.current;
            if (mouse != null && _cam.GroundPoint(mouse.position.ReadValue(), out var p))
                Hovered = Footprint.Contains(new Vector2(p.x, p.z));
            bool open = ForceOpen ?? (Hovered || _cam.Distance < _cfg.roofOpenDistance);
            RoofAlpha = Mathf.MoveTowards(RoofAlpha, open ? 0f : 1f, _cfg.roofFadeSpeed * dt);
            ApplyRoof();
        }

        void ApplyRoof()
        {
            if (Roof == null) return;
            _mpb ??= new MaterialPropertyBlock();
            bool visible = RoofAlpha > 0.02f;
            bool fading = RoofAlpha < 0.99f;
            var lp = Roof.localPosition;
            lp.y = (1f - RoofAlpha) * _cfg.roofLift;
            Roof.localPosition = lp;
            for (int i = 0; i < RoofRenderers.Length; i++)
            {
                var r = RoofRenderers[i];
                r.enabled = visible;
                if (!visible) continue;
                var mat = fading ? RoofFade : RoofOpaque;
                if (r.sharedMaterial != mat) r.sharedMaterial = mat;
                r.GetPropertyBlock(_mpb);
                var c = mat.GetColor(BaseColor);
                c.a = RoofAlpha;
                _mpb.SetColor(BaseColor, c);
                r.SetPropertyBlock(_mpb);
                r.shadowCastingMode = fading ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }
    }
}
