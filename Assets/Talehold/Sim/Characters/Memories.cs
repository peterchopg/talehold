using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    /// <summary>기억 하나 (03 3.12).</summary>
    public sealed class Memory
    {
        public MemoryId Id { get; }
        public int Day { get; }
        public string Type { get; }
        /// <summary>관련 인물. 없으면 null.</summary>
        public CharacterId? Subject { get; }
        public int Emotion { get; }
        public float Strength { get; internal set; }
        public bool IsCore { get; }
        /// <summary>이 기억을 만든 사실.</summary>
        public EntryId CauseEntry { get; }

        internal Memory(MemoryId id, int day, string type, CharacterId? subject, int emotion, float strength, bool core, EntryId cause)
        {
            Id = id;
            Day = day;
            Type = type;
            Subject = subject;
            Emotion = emotion;
            Strength = strength;
            IsCore = core;
            CauseEntry = cause;
        }

        /// <summary>가산에 쓰는 강도: 핵심 기억은 100.</summary>
        public float EffectiveStrength => IsCore ? 100f : Strength;
    }

    /// <summary>
    /// 캐릭터의 기억 목록 (03 3.12 구현 규칙). 일반 기억 상한을 넘으면 약한(같으면 오래된) 것부터 지운다. 핵심 기억은 지우지 않는다.
    /// </summary>
    public sealed class MemoryList
    {
        readonly List<Memory> _items = new List<Memory>();

        public IReadOnlyList<Memory> Items => _items;

        /// <summary>기억을 더한다. 원인 사실 ID가 꼭 있어야 한다(12.6).</summary>
        public Memory Add(World world, MemoryDef def, CharacterId? subject, EntryId cause, MemoryBalance b, bool friendSubject = false)
        {
            if (!cause.IsValid) throw new ArgumentException("기억은 원인 사실이 있어야 합니다 (12.6)", nameof(cause));
            int emotion = friendSubject && def.EmotionFriend.HasValue ? def.EmotionFriend.Value : def.Emotion;
            var m = new Memory(world.Ids.NextMemory(), world.Clock.Day, def.Id, subject, emotion, def.Strength, Math.Abs(emotion) >= b.CoreEmotion, cause);
            _items.Add(m);
            Trim(b.MaxMemories);
            world.OnMemoryAdded(this, m); // 동기 계기 (04 4.15)
            return m;
        }

        void Trim(int max)
        {
            while (_items.Count(m => !m.IsCore) > max)
            {
                var weakest = _items.Where(m => !m.IsCore).OrderBy(m => m.Strength).ThenBy(m => m.Id.Value).First();
                _items.Remove(weakest);
            }
        }

        /// <summary>하루 감쇠: 일반 기억 강도 −decay (음수 감정이면 × negativeMultiplier), 0 이하이면 지운다.</summary>
        internal void Decay(float decay, float negativeMultiplier)
        {
            foreach (var m in _items)
                if (!m.IsCore) m.Strength -= m.Emotion < 0 ? decay * negativeMultiplier : decay;
            _items.RemoveAll(m => !m.IsCore && m.Strength <= 0f);
        }

        public bool Has(string type, CharacterId? subject = null) =>
            _items.Any(m => m.Type == type && (!subject.HasValue || m.Subject == subject));

        public IEnumerable<Memory> About(CharacterId subject) => _items.Where(m => m.Subject == subject);

        public bool HasCoreAbout(CharacterId subject) => _items.Any(m => m.IsCore && m.Subject == subject);
    }

    /// <summary>매일 00:00 기억 감쇠 (03 3.12 구현 규칙).</summary>
    public static class MemoryDecay
    {
        public static void Run(World world, GameData data)
        {
            var b = data.Balance.Memory;
            foreach (var c in world.Characters.All.OrderBy(c => c.Id.Value))
            {
                float neg = data.Races.Find(r => r.Id == c.RaceId)?.NegativeMemoryDecayMultiplier ?? 1f;
                c.Memories.Decay(b.DecayPerDay, neg);
            }
        }

        /// <summary>
        /// 죽은 주민의 친구들에게 FriendDied 기억과 "친구가 죽음" 기분 요인 (03 3.9, 원인 = 사망 사실).
        /// 기분 요인은 죽은 사람마다 따로 쌓인다(stackKey = 죽은 사람 ID).
        /// </summary>
        public static void FriendDied(World world, GameData data, Character dead, EntryId deathFact)
        {
            var b = data.Balance.Memory;
            var def = data.Memory("FriendDied");
            if (def == null) return;
            var mood = b.FriendDiedMoodFactor == null ? null : data.MoodFactors.Find(f => f.Id == b.FriendDiedMoodFactor);
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active && c != dead).OrderBy(c => c.Id.Value))
            {
                var label = world.Relations.Get(c.Id, dead.Id)?.Label;
                if (label == null || !b.FriendLabels.Contains(label)) continue;
                c.Memories.Add(world, def, dead.Id, deathFact, b);
                if (mood == null) continue;
                float race = data.Races.Find(r => r.Id == c.RaceId)?.MoodFactorMultiplier ?? 1f;
                c.MoodFactors.Add(mood, world.Clock.Tick, race, dead.Id.Value, deathFact);
            }
        }
    }
}
