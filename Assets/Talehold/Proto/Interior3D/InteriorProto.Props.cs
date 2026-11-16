using System;
using System.Collections.Generic;
using UnityEngine;

namespace Talehold.Proto
{
    /// <summary>3D 배경 모델 하나 (09 9.15): 가구 ID → 모델과 꺼낸 텍스처.</summary>
    [Serializable]
    public class PropModel
    {
        public string id;
        public GameObject prefab;
        public Texture2D texture;
    }

    public sealed partial class InteriorProto
    {
        [Header("3D 배경 모델 (09 9.15)")]
        [Tooltip("InteriorProtoTools.Setup이 Assets/Art/Props3D에서 채운다")]
        public List<PropModel> PropModels = new List<PropModel>();
        public bool UsePropModels = true;

        /// <summary>가구 정의에 모델이 있으면 그 모델을 칸 묶음 크기(size)에 맞춰 세운다. 없으면 false(도형으로 짓는다).</summary>
        bool TryModel(Transform parent, ProtoPiece p, Vector3 at, Vector3 size)
        {
            if (!UsePropModels || string.IsNullOrEmpty(p.model)) return false;
            var pm = PropModels.Find(m => m.id == p.model && m.prefab != null);
            if (pm == null) return false;
            if (p.anchor == "north") at += Vector3.forward * (1f - size.z) / 2f;

            // 바깥 틀은 돌리지 않고(월드 축으로 늘인다), 안쪽 모델만 앞 방향(yaw)으로 돌린다
            var frame = new GameObject("Prop " + p.model).transform;
            frame.SetParent(parent, false);
            var model = Instantiate(pm.prefab, frame);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, p.yaw, 0f);
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return false;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            // 바닥 가운데를 칸 묶음 가운데 바닥(at + y)에 맞춘다 (틀 기준 좌표로 계산한 뒤 늘인다)
            var local = new Vector3(b.center.x, b.min.y, b.center.z) - frame.position;
            frame.localScale = new Vector3(size.x / Mathf.Max(0.01f, b.size.x), size.y / Mathf.Max(0.01f, b.size.y), size.z / Mathf.Max(0.01f, b.size.z));
            frame.position = at + Vector3.up * p.y - Vector3.Scale(local, frame.localScale);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var r in rs)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(lit);
                    var tex = mats[i] != null && mats[i].mainTexture != null ? mats[i].mainTexture : pm.texture;
                    if (tex != null) m.SetTexture("_BaseMap", tex);
                    m.SetFloat("_Smoothness", 0f);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            return true;
        }
    }
}
