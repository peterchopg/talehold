using System;
using System.Collections.Generic;
using UnityEngine;

namespace Talehold.View.Art
{
    /// <summary>
    /// ID → 에셋 (09 9.7). 에디터 도구(Talehold/Art/Rebuild Registry)가 Assets/Art를 훑어
    /// Assets/Resources/ArtRegistry.asset을 채운다. 없는 ID는 null을 돌려주고, 부르는 쪽이 임시 에셋(화이트박스)을 쓴다(9.8).
    /// </summary>
    [CreateAssetMenu(menuName = "Talehold/Art Registry", fileName = "ArtRegistry")]
    public sealed class ArtRegistry : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public ArtKind Kind;
            public string Id;
            public string Variant;
            public Sprite Sprite;
        }

        /// <summary>3D 모델 (09 9.15): Props3D/{id}/{id}.fbx와 꺼낸 텍스처.</summary>
        [Serializable]
        public sealed class ModelEntry
        {
            public string Id;
            public GameObject Prefab;
            public Texture2D Texture;
        }

        public const string ResourceName = "ArtRegistry";

        [SerializeField] List<Entry> entries = new List<Entry>();
        [SerializeField] List<ModelEntry> models = new List<ModelEntry>();

        public IReadOnlyList<ModelEntry> Models => models;
        public void SetModels(IEnumerable<ModelEntry> list) => models = new List<ModelEntry>(list);

        /// <summary>3D 모델. 없으면 null(상자로 그린다).</summary>
        public ModelEntry Model(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var m in models) if (m.Id == id && m.Prefab != null) return m;
            return null;
        }

        Dictionary<ArtKey, Sprite> _index;
        readonly HashSet<ArtKey> _warned = new HashSet<ArtKey>();

        public IReadOnlyList<Entry> Entries => entries;

        /// <summary>게임이 쓰는 레지스트리. Resources에 없으면 빈 레지스트리(전부 임시 에셋).</summary>
        public static ArtRegistry Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<ArtRegistry>(ResourceName);
                    if (_current == null) _current = CreateInstance<ArtRegistry>();
                }
                return _current;
            }
            set => _current = value;
        }
        static ArtRegistry _current;

        public void SetEntries(IEnumerable<Entry> list)
        {
            entries = new List<Entry>(list);
            _index = null;
            _warned.Clear();
        }

        public Sprite Find(ArtKey key)
        {
            if (_index == null)
            {
                _index = new Dictionary<ArtKey, Sprite>();
                foreach (var e in entries)
                    if (e.Sprite != null) _index[new ArtKey(e.Kind, e.Id, e.Variant)] = e.Sprite;
            }
            return _index.TryGetValue(key, out var s) ? s : null;
        }

        /// <summary>찾고, 없으면 처음 한 번만 경고를 남긴다(오류 아님, 9.7).</summary>
        public Sprite FindOrWarn(ArtKey key)
        {
            var s = Find(key);
            if (s == null && entries.Count > 0 && _warned.Add(key)) Debug.LogWarning($"[Art] 에셋 없음, 임시 에셋 사용: {key}");
            return s;
        }

        /// <summary>캐릭터 정면 (원형 ID). PSB 리그는 9.2 단계에서 바꾼다.</summary>
        public Sprite Character(string archetypeId) => FindOrWarn(new ArtKey(ArtKind.Character, archetypeId, "front"));

        /// <summary>타일 텍스처 (09 9.16): Tiles/{tileId}. 없으면 null(색으로 그린다).</summary>
        public Texture2D Tile(string tileId) => string.IsNullOrEmpty(tileId) ? null : Find(new ArtKey(ArtKind.Tile, tileId))?.texture;

        /// <summary>원형 도트 시트 (09 9.14·9.17): Characters/{id}/{id}_sheet. 없으면 경고 한 번, null.</summary>
        public Texture2D CharacterSheet(string archetypeId, string sheet = "base") =>
            (sheet == "base" ? FindOrWarn(new ArtKey(ArtKind.Character, archetypeId, "sheet"))
                : Find(new ArtKey(ArtKind.Character, archetypeId, sheet)))?.texture;

        public Sprite Enemy(string enemyId) => FindOrWarn(new ArtKey(ArtKind.Enemy, enemyId, "front"));

        /// <summary>초상화: 그 감정이 없으면 calm, 그것도 없으면 null.</summary>
        public Sprite Portrait(string id, string emotion) =>
            Find(new ArtKey(ArtKind.Portrait, id, emotion)) ?? FindOrWarn(new ArtKey(ArtKind.Portrait, id, Talehold.Data.EmotionIds.Calm));
    }
}
