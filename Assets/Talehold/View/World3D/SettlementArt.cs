using System;
using UnityEngine;

namespace Talehold.View.World3D
{
    // One catalog keeps scene and Player builds on the same model/material bindings.
    [CreateAssetMenu(menuName = "Talehold/Settlement Art")]
    public sealed class SettlementArt : ScriptableObject
    {
        [Serializable]
        public sealed class Body
        {
            public string id;
            public GameObject model;
            public Material material;
            public RuntimeAnimatorController controller;
            public float height;
            public string hiddenMesh;
        }

        [Serializable]
        public sealed class Pose
        {
            public string motion, stance, arms;
        }

        public Body[] residents;
        public Body enemy;
        public Pose[] poses;
        public Mesh roof;
        public Material shingles, grass, path, timber, stone, field;
        public GameObject tree, bucket;
        public Material bucketMaterial;
        public Material leaves;

        public Body Resident(string id) => Array.Find(residents, b => b.id == id) ?? residents[0];

        public static Animator Spawn(Body body, Transform parent)
        {
            var model = Instantiate(body.model, parent, false);
            model.transform.localPosition = Vector3.zero;
            if (!string.IsNullOrEmpty(body.hiddenMesh))
                foreach (var prop in model.GetComponentsInChildren<MeshFilter>())
                    prop.gameObject.SetActive(false);
            var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            Bounds bounds = default;
            bool first = true;
            foreach (var r in renderers)
            {
                if (r.name == body.hiddenMesh) { r.enabled = false; continue; }
                if (body.material != null) r.sharedMaterial = body.material;
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!first && bounds.size.y > 0f)
            {
                float scale = body.height / bounds.size.y;
                model.transform.localScale *= scale;
                model.transform.position += Vector3.up * ((parent.position.y - bounds.min.y) * scale);
            }
            var animator = model.GetComponentInChildren<Animator>() ?? model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = body.controller;
            return animator;
        }
    }
}
