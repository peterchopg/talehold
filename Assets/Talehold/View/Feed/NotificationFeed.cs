using System.Collections.Generic;
using Talehold.Data;
using Talehold.Data.Text;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.View.Feed
{
    /// <summary>피드에 넣을 사실 하나. 문구는 이미 만들어 둔다(07 7.12).</summary>
    public readonly struct FeedFact
    {
        public readonly long FactId;
        public readonly LogType Type;
        public readonly string SubType;
        public readonly int Importance;
        public readonly long Tick;
        public readonly IReadOnlyList<CharacterId> Actors;
        public readonly string Text;
        /// <summary>묶었을 때 보여 줄 종류 이름(상호작용 name). 없으면 null.</summary>
        public readonly string KindName;
        /// <summary>문구 키 (7.12). 같은 키끼리 묶는다 (17.14). 없으면 null.</summary>
        public readonly string TextKey;

        public FeedFact(long factId, LogType type, string subType, int importance, long tick,
            IReadOnlyList<CharacterId> actors, string text, string kindName = null, string textKey = null)
        {
            TextKey = textKey;
            FactId = factId;
            Type = type;
            SubType = subType;
            Importance = importance;
            Tick = tick;
            Actors = actors ?? new CharacterId[0];
            Text = text;
            KindName = kindName;
        }

        public static FeedFact From(LogEntry e, GameData data)
        {
            string kind = e.Type == LogType.Interaction ? data.Interaction(e.SubType)?.Name : null;
            string text = data.Strings.Get(e.TextKey, e.TextArgs);
            var speaker = e.Type == LogType.Storylet ? data.Storylets.Find(s => s.Id == e.SubType)?.SpeakerKey : null;
            if (speaker != null) text = data.Strings.Get(speaker) + ": " + text; // 부관 대사 (07 7.13)
            return new FeedFact(e.Id.Value, e.Type, e.SubType, e.Importance, e.Tick, e.Actors, text, kind, e.TextKey);
        }
    }

    /// <summary>피드 한 칸. 가벼운 소식이 같은 종류로 연달아 오면 Count가 늘어난다.</summary>
    public sealed class FeedItem
    {
        public LogType Type { get; internal set; }
        public string SubType { get; internal set; }
        public long FirstFactId { get; internal set; }
        public long LastFactId { get; internal set; }
        public int Count { get; internal set; }
        /// <summary>묶인 사실 중 가장 높은 중요도.</summary>
        public int Importance { get; internal set; }
        public bool Highlight { get; internal set; }
        public long Tick { get; internal set; }
        public IReadOnlyList<CharacterId> Actors { get; internal set; }
        public string Text { get; internal set; }
        public string KindName { get; internal set; }
        public string TextKey { get; internal set; }
        /// <summary>묶인 사실들의 첫 관련 캐릭터 (17.14: "… 외 N명").</summary>
        public List<CharacterId> People { get; } = new List<CharacterId>();
        /// <summary>묶인 사실들의 관련 캐릭터 묶음(순서 무시)과 순서까지 본 것. 같은 두 사람이 양쪽으로 바뀌면 "(서로)".</summary>
        internal readonly HashSet<string> Sets = new HashSet<string>();
        internal readonly HashSet<string> Orders = new HashSet<string>();
        internal bool Multi;

        internal void Note(IReadOnlyList<CharacterId> actors)
        {
            if (actors.Count == 0) return;
            if (!People.Contains(actors[0])) People.Add(actors[0]);
            var ids = new List<int>();
            foreach (var a in actors) ids.Add(a.Value);
            Orders.Add(string.Join(",", ids));
            ids.Sort();
            Sets.Add(string.Join(",", ids));
            Multi |= actors.Count > 1;
        }

        /// <summary>화면에 보일 한 줄.</summary>
        public string Label(Strings strings)
        {
            if (Count <= 1) return Text;
            if (Sets.Count > 1) // 다른 사람들 (17.14): 한 사람 소식이면 "외 N명", 둘이 얽힌 소식이면 "외 N건"
                return Multi ? strings.Get("feed.group", Text, (Sets.Count - 1).ToString()) : strings.Get("feed.group.people", Text, (Sets.Count - 1).ToString());
            if (Multi && Orders.Count > 1) return strings.Get("feed.group.mutual", Text); // 같은 두 사람이 양쪽으로
            return KindName != null
                ? strings.Get("feed.group.named", KindName, Count.ToString(), Text)
                : strings.Get("feed.group", Text, (Count - 1).ToString());
        }
    }

    /// <summary>
    /// 알림 피드 (07 7.3, 7.7). 중요도 기준 이상 사실을 최근 N칸까지 새 것부터 보관한다. 순수 C#.
    /// </summary>
    public sealed class NotificationFeed
    {
        readonly List<FeedItem> _items = new List<FeedItem>();
        readonly FeedBalance _balance;

        public NotificationFeed(FeedBalance balance) => _balance = balance ?? new FeedBalance();

        /// <summary>새 것이 앞.</summary>
        public IReadOnlyList<FeedItem> Items => _items;

        /// <summary>피드에 들어갔으면(새 칸이든 묶였든) true.</summary>
        public bool Add(in FeedFact f)
        {
            if (f.Importance < _balance.MinImportance) return false;

            // 같은 문구 키가 groupMinutes 안에 다시 오면 그 칸에 묶고 맨 위로 (7.7, 17.14). 장면인 사실은 묶지 않는다.
            if (f.TextKey != null && !_balance.Ungrouped.Contains(f.Type.ToString()) && !_balance.UngroupedSubTypes.Contains(f.SubType))
                for (int i = 0; i < _items.Count; i++)
                {
                    var it = _items[i];
                    if (it.TextKey != f.TextKey || f.Tick - it.Tick > _balance.GroupMinutes) continue;
                    Merge(it, f);
                    _items.RemoveAt(i);
                    _items.Insert(0, it);
                    return true;
                }

            if (_items.Count > 0 && !_items[0].Highlight && f.Importance < _balance.HighlightImportance
                && _items[0].Type == f.Type && _items[0].SubType == f.SubType)
            {
                Merge(_items[0], f);
                return true;
            }

            var item = new FeedItem
            {
                Type = f.Type,
                SubType = f.SubType,
                FirstFactId = f.FactId,
                LastFactId = f.FactId,
                Count = 1,
                Importance = f.Importance,
                Highlight = f.Importance >= _balance.HighlightImportance,
                Tick = f.Tick,
                Actors = f.Actors,
                Text = f.Text,
                KindName = f.KindName,
                TextKey = f.TextKey,
            };
            item.Note(f.Actors);
            _items.Insert(0, item);
            if (_items.Count > _balance.MaxItems) _items.RemoveRange(_balance.MaxItems, _items.Count - _balance.MaxItems);
            return true;
        }

        void Merge(FeedItem it, in FeedFact f)
        {
            it.Count++;
            it.LastFactId = f.FactId;
            it.Tick = f.Tick;
            it.Actors = f.Actors;
            it.Text = f.Text;
            it.Note(f.Actors);
            if (f.Importance > it.Importance) it.Importance = f.Importance;
            it.Highlight = it.Importance >= _balance.HighlightImportance;
        }
    }
}
