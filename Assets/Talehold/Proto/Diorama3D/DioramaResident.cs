using System.Collections.Generic;
using UnityEngine;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 주민 하나: KayKit Rig_Medium 몸 + 부품·소품 + 공유 애니메이터(09 9.0.4·9.0.5).
    /// 동작은 두 층이다. base(온몸 클립)와 arms(상체만 겹치는 클립: 나르기·먹기·말하기).
    /// 상태 이름 = diorama.json motions의 id라서, 동작을 하나 더하면 데이터 한 줄 + 클립 하나로 세 명 모두에게 붙는다.
    /// </summary>
    public sealed class DioramaResident : MonoBehaviour
    {
        public string Id;
        public string DisplayName;
        public Color PersonalColor = Color.white;
        public Animator Animator;
        public Transform HandRight, HandLeft, Head;
        public Transform ToolRight;
        /// <summary>손에 드는 물건(빵 바구니 등). 나르기 동작일 때 왼손·오른손 사이에 붙는다.</summary>
        public Transform Carried;
        public Renderer[] FaceRenderers = new Renderer[0];
        public Texture2D[] Faces = new Texture2D[0];
        /// <summary>표정 부품 묶음(0 평온 = 없음, 1 기쁨, 2 슬픔 …). 얼굴 텍스처를 갖추기 전의 자리 표시(9.0.4).</summary>
        public GameObject[] ExpressionParts = new GameObject[0];

        public string BaseMotion { get; private set; } = "idle";
        public string ArmsMotion { get; private set; } = "";
        public int Expression { get; private set; }

        float _walkSpeed = 1.25f, _turnSpeed = 540f, _fade = 0.2f;
        readonly List<Vector3> _path = new List<Vector3>();
        int _pathIndex;
        string _arriveMotion = "idle";
        Quaternion? _arriveFacing;
        float _armsWeight, _armsGoal;
        const int ArmsLayer = 1;
        static readonly int FaceTex = Shader.PropertyToID("_BaseMap");
        MaterialPropertyBlock _mpb;

        public bool Moving => _pathIndex < _path.Count;

        public void Configure(float walkSpeed, float turnSpeed, float fade)
        {
            _walkSpeed = walkSpeed;
            _turnSpeed = turnSpeed;
            _fade = fade;
        }

        /// <summary>온몸 동작을 바꾼다(같은 동작이면 그대로).</summary>
        public void PlayBase(string motion, bool restart = false)
        {
            if (string.IsNullOrEmpty(motion)) motion = "idle";
            if (!restart && motion == BaseMotion) return;
            BaseMotion = motion;
            if (Animator != null && Animator.isActiveAndEnabled)
                Animator.CrossFadeInFixedTime(motion, _fade, 0);
        }

        /// <summary>상체 겹침 동작. 빈 문자열이면 상체 층을 끈다.</summary>
        public void PlayArms(string motion)
        {
            motion ??= "";
            if (motion == ArmsMotion) return;
            ArmsMotion = motion;
            _armsGoal = motion.Length > 0 ? 1f : 0f;
            if (motion.Length > 0 && Animator != null && Animator.isActiveAndEnabled)
                Animator.CrossFadeInFixedTime(motion, _fade, ArmsLayer);
            if (Carried != null) Carried.gameObject.SetActive(motion == "carry");
        }

        public void SetExpression(int index)
        {
            Expression = index;
            for (int i = 0; i < ExpressionParts.Length; i++)
                if (ExpressionParts[i] != null) ExpressionParts[i].SetActive(i == index);
            if (Faces.Length == 0) return;
            _mpb ??= new MaterialPropertyBlock();
            var tex = Faces[Mathf.Clamp(index, 0, Faces.Length - 1)];
            for (int i = 0; i < FaceRenderers.Length; i++)
            {
                FaceRenderers[i].GetPropertyBlock(_mpb);
                _mpb.SetTexture(FaceTex, tex);
                FaceRenderers[i].SetPropertyBlock(_mpb);
            }
        }

        /// <summary>점들을 따라 걷고, 도착하면 arrive 동작을 한다.</summary>
        public void WalkTo(IList<Vector3> points, string arrive = "idle", Quaternion? facing = null)
        {
            _path.Clear();
            for (int i = 0; i < points.Count; i++) _path.Add(points[i]);
            _pathIndex = 0;
            _arriveMotion = arrive;
            _arriveFacing = facing;
            if (_path.Count > 0) PlayBase("walk");
        }

        public void Face(Quaternion rotation) { transform.rotation = rotation; }

        void Update() { Step(Time.deltaTime); }

        public void Step(float dt)
        {
            if (_pathIndex < _path.Count)
            {
                var goal = _path[_pathIndex];
                var pos = transform.position;
                var to = goal - pos;
                to.y = 0;
                float dist = to.magnitude;
                if (dist > 1e-3f)
                {
                    var want = Quaternion.LookRotation(to / dist, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, want, _turnSpeed * dt);
                }
                float stepLen = _walkSpeed * dt;
                if (stepLen >= dist)
                {
                    transform.position = new Vector3(goal.x, goal.y, goal.z);
                    _pathIndex++;
                    if (_pathIndex >= _path.Count)
                    {
                        if (_arriveFacing.HasValue) transform.rotation = _arriveFacing.Value;
                        PlayBase(_arriveMotion);
                    }
                }
                else transform.position = pos + to / dist * stepLen;
            }
            if (Animator != null && Animator.layerCount > ArmsLayer)
            {
                _armsWeight = Mathf.MoveTowards(_armsWeight, _armsGoal, dt / Mathf.Max(0.01f, _fade));
                Animator.SetLayerWeight(ArmsLayer, _armsWeight);
            }
        }

        /// <summary>스냅샷용(에디트 모드): 두 층을 정해진 진행도(0~1)로 바로 세운다.</summary>
        public void Pose(string baseMotion, string armsMotion, float normalized)
        {
            BaseMotion = baseMotion;
            ArmsMotion = armsMotion ?? "";
            _armsGoal = _armsWeight = ArmsMotion.Length > 0 ? 1f : 0f;
            if (Carried != null) Carried.gameObject.SetActive(ArmsMotion == "carry");
            if (Animator == null) return;
            Animator.Rebind();
            Animator.Play(baseMotion, 0, normalized);
            if (ArmsMotion.Length > 0) Animator.Play(ArmsMotion, ArmsLayer, normalized);
            Animator.SetLayerWeight(ArmsLayer, _armsWeight);
            Animator.Update(0f);
        }

        /// <summary>스냅샷용: 애니메이터를 t초 진행시킨다.</summary>
        public void Sample(float seconds)
        {
            if (Animator == null) return;
            Animator.SetLayerWeight(ArmsLayer, _armsGoal);
            _armsWeight = _armsGoal;
            Animator.Update(seconds);
        }

        /// <summary>머리 위 말풍선·아이콘을 붙일 월드 점.</summary>
        public Vector3 HeadTop => Head != null ? Head.position + Vector3.up * 1.1f * transform.lossyScale.y : transform.position + Vector3.up * 1.4f;
    }
}
