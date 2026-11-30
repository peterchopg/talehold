using System;
using System.Collections.Generic;
using Talehold.Sim.Core;

namespace Talehold.Sim.Log
{
    // 사실과 원인 링크 (docs/spec/12-causality.md 12.3, 12.4).

    public enum LogType { Command, Decision, Interaction, Outcome, StateChange, Threshold, Storylet, Battle, Death, Hero, Economy, Phase }

    public enum Tier { Volatile, Permanent }

    /// <summary>원인의 네 종류 (12.4): 계기, 동기, 배경, 성주의 결정.</summary>
    public enum CauseKind { Trigger, Motive, Condition, Command }

    [Flags]
    public enum LogFlags
    {
        None = 0,
        Refusal = 1,
        CounterTrait = 2,
        Heroic = 4,
        Underdog = 8,
        PlayerDecision = 16,
    }

    /// <summary>사실 → 앞선 사실 화살표. Share는 이 결과에서 그 원인이 차지한 비중(0~1).</summary>
    public readonly struct CauseLink
    {
        public readonly EntryId Entry;
        public readonly CauseKind Kind;
        public readonly float Share;
        public readonly string LabelKey;

        public CauseLink(EntryId entry, CauseKind kind, float share, string labelKey = null)
        {
            Entry = entry;
            Kind = kind;
            Share = share;
            LabelKey = labelKey;
        }

        public override string ToString() => $"{Kind} #{Entry.Value} {Share:0.00}";
    }

    /// <summary>사실 하나 (12.3). 추가만 가능하고, 바뀌는 것은 단계(임시 → 영구 승격)뿐이다.</summary>
    public sealed class LogEntry
    {
        public EntryId Id { get; }
        public long Tick { get; }
        public LogType Type { get; }
        /// <summary>세부 종류 (PascalCase, 08 8.6). 예: Stress70, AssignJob.</summary>
        public string SubType { get; }
        /// <summary>관련 캐릭터. 첫 번째가 주체.</summary>
        public IReadOnlyList<CharacterId> Actors { get; }
        public int Importance { get; }
        public Tier Tier { get; internal set; }
        /// <summary>비중 순 최대 N개 저장 (12.8). 표시는 앞에서부터.</summary>
        public IReadOnlyList<CauseLink> Causes { get; }
        public LogFlags Flags { get; }
        public string TextKey { get; }
        public IReadOnlyList<string> TextArgs { get; }
        /// <summary>말풍선 대사의 줄 ID (05 5.9). 상호작용 사실에만, 고를 줄이 없으면 null.</summary>
        public string LineId { get; internal set; }
        public string LineTopicTextKey { get; internal set; }
        /// <summary>줄기 단계 스토리렛 사실의 줄기 (12.9). 단발이면 null.</summary>
        public string ArcId { get; internal set; }
        public int ArcStep { get; internal set; }
        public bool ArcFinal { get; internal set; }

        internal LogEntry(EntryId id, long tick, LogType type, string subType, IReadOnlyList<CharacterId> actors, int importance,
            Tier tier, IReadOnlyList<CauseLink> causes, LogFlags flags, string textKey, IReadOnlyList<string> textArgs)
        {
            Id = id;
            Tick = tick;
            Type = type;
            SubType = subType;
            Actors = actors;
            Importance = importance;
            Tier = tier;
            Causes = causes;
            Flags = flags;
            TextKey = textKey;
            TextArgs = textArgs;
        }

        public override string ToString() => $"#{Id.Value} [{Type}/{SubType}] {Tier} imp{Importance} causes({string.Join(", ", Causes)})";
    }

    /// <summary>원인 후보. EventLog가 12.8 규칙으로 골라 CauseLink로 남긴다.</summary>
    public readonly struct CauseCandidate
    {
        public readonly EntryId Entry;
        public readonly CauseKind Kind;
        public readonly float Share;
        public readonly string LabelKey;

        public CauseCandidate(EntryId entry, CauseKind kind, float share, string labelKey = null)
        {
            Entry = entry;
            Kind = kind;
            Share = share;
            LabelKey = labelKey;
        }
    }

    /// <summary>사실이 기록됐다. 틱 11단계에서 View로 나간다 (08 8.4).</summary>
    public sealed class FactRecorded : SimEvent
    {
        public LogEntry Entry { get; }

        public FactRecorded(LogEntry entry) => Entry = entry;
    }
}
