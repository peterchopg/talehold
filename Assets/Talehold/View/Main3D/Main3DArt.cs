using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// Main3D가 쓰는 모델·재질·동작 묶음(09 9.0.12). 에디터 도구(Talehold/Main3D/장면 만들기)가 Art3D/Trial2에서 채운다.
    /// 실행 중에는 이 자산 하나만 본다(Resources·경로 문자열을 쓰지 않는다).
    /// </summary>
    [CreateAssetMenu(menuName = "Talehold/Main3D Art")]
    public sealed class Main3DArt : ScriptableObject
    {
        [Serializable]
        public sealed class Model
        {
            public string id;
            public GameObject prefab;
            public Material material;
            /// <summary>밤 재질(칠해진 창·등불 유리 발광). 없으면 null.</summary>
            public Material night;
        }

        public Model[] models = new Model[0];
        public Model[] residents = new Model[0];
        public RuntimeAnimatorController residentController;
        /// <summary>땅 층: 짧은 풀, 짙은 풀, 흙, 밭흙 (Main3DPlan 순서).</summary>
        public TerrainLayer[] groundLayers = new TerrainLayer[0];
        public Material terrainMaterial;
        public VolumeProfile post;
        /// <summary>선택 고리 재질(빌드에서 Shader.Find가 셰이더를 못 찾으므로 자산으로 넘긴다).</summary>
        public Material selection;
        /// <summary>모델이 없는 가구 상자용 URP Lit 재질(색은 실행 중 복사본에 입힌다).</summary>
        public Material placeholder;
        /// <summary>열린 건물 바닥판·허리 벽 재질(15.2 3D 보기 규칙).</summary>
        public Material interiorFloor, interiorWall;
        /// <summary>조립 건물 재질(09 9.0.6): 기단 돌, 목골조 나무, 지붕 널.</summary>
        public Material modularStone, modularWood, modularRoof;
        /// <summary>실내 깔개(09 9.0.6 실내 꾸밈).</summary>
        public Material interiorRug;
        /// <summary>시설별 양식 재질(09 9.0.6, view3d.json modularMaterials). 장면 만들기가 굽는다.</summary>
        public NamedMaterial[] modularMaterials = new NamedMaterial[0];

        [System.Serializable]
        public sealed class NamedMaterial
        {
            public string id;
            public Material material;
        }

        /// <summary>양식 재질 ID → 재질. 없거나 비면 fallback.</summary>
        public Material ModularMat(string id, Material fallback)
        {
            if (string.IsNullOrEmpty(id)) return fallback;
            foreach (var m in modularMaterials) if (m != null && m.id == id && m.material != null) return m.material;
            return fallback;
        }
        /// <summary>URP 자산의 3D(Universal) 렌더러 번호. 프로젝트 기본은 2D 렌더러라 지형이 그려지지 않는다.</summary>
        public int rendererIndex = -1;

        public Model Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var m in models) if (m != null && m.id == id && m.prefab != null) return m;
            return null;
        }

        public Model Resident(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var m in residents) if (m != null && m.id == id && m.prefab != null) return m;
            return null;
        }
    }
}
