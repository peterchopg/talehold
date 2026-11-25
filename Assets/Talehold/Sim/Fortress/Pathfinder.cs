using System.Collections.Generic;
using Talehold.Data;

namespace Talehold.Sim.Fortress
{
    /// <summary>
    /// 8방향 A* (08 8.4). 비용은 정수(직선 10, 대각선 14), 휴리스틱은 옥타일 거리.
    /// 열린 목록은 (f, h, 넣은 순서)가 작은 것부터 꺼내고, g가 같으면 먼저 찾은 경로를 유지한다.
    /// 그래서 같은 입력이면 항상 같은 경로가 나온다. 작업 배열은 인스턴스가 재사용한다(정적 상태 없음).
    /// </summary>
    public sealed class Pathfinder
    {
        public const int StraightCost = 10;
        public const int DiagonalCost = 14;

        readonly WalkableGrid _grid;
        readonly int[] _g;
        readonly int[] _parent;
        readonly int[] _openStamp;
        readonly int[] _closedStamp;
        readonly List<Node> _heap = new List<Node>();
        int _search;
        int _sequence;

        readonly struct Node
        {
            public readonly int F;
            public readonly int H;
            public readonly int Seq;
            public readonly int G;
            public readonly int Index;

            public Node(int f, int h, int seq, int g, int index)
            {
                F = f;
                H = h;
                Seq = seq;
                G = g;
                Index = index;
            }

            public bool Before(Node o) => F != o.F ? F < o.F : H != o.H ? H < o.H : Seq < o.Seq;
        }

        public Pathfinder(WalkableGrid grid)
        {
            _grid = grid;
            int n = grid.Width * grid.Height;
            _g = new int[n];
            _parent = new int[n];
            _openStamp = new int[n];
            _closedStamp = new int[n];
        }

        public WalkableGrid Grid => _grid;

        public static int Heuristic(Tile a, Tile b)
        {
            int dx = a.X > b.X ? a.X - b.X : b.X - a.X;
            int dy = a.Y > b.Y ? a.Y - b.Y : b.Y - a.Y;
            int diag = dx < dy ? dx : dy;
            int straight = (dx > dy ? dx : dy) - diag;
            return diag * DiagonalCost + straight * StraightCost;
        }

        /// <summary>
        /// 출발 칸을 뺀, 도착 칸까지의 칸 목록. 출발 = 도착이면 빈 목록.
        /// 출발·도착이 걸을 수 없거나 닿지 않으면 null. maxExpand > 0이면 그만큼 칸을 펼쳐도 못 찾을 때 null(사람을 피하는 우회, 15.3).
        /// </summary>
        public List<Tile> FindPath(Tile start, Tile goal, System.Predicate<Tile> blocked = null, int maxExpand = 0)
        {
            if (!_grid.IsWalkable(start) || !_grid.IsWalkable(goal) || (goal != start && blocked?.Invoke(goal) == true)) return null;
            if (start == goal) return new List<Tile>();

            _search++;
            _sequence = 0;
            _heap.Clear();

            int startIndex = _grid.Index(start);
            int goalIndex = _grid.Index(goal);
            Open(startIndex, 0, -1, goal);

            while (_heap.Count > 0)
            {
                var node = Pop();
                if (_closedStamp[node.Index] == _search || node.G != _g[node.Index]) continue; // 이미 처리했거나 낡은 항목
                _closedStamp[node.Index] = _search;
                if (node.Index == goalIndex) return Build(goalIndex);
                if (maxExpand > 0 && --maxExpand == 0) return null; // 우회 탐색 상한

                var tile = _grid.At(node.Index);
                for (int dir = 0; dir < WalkableGrid.Directions.Count; dir++)
                {
                    if (!_grid.CanStep(tile, dir)) continue;
                    var d = WalkableGrid.Directions[dir];
                    var neighbor = new Tile(tile.X + d.X, tile.Y + d.Y);
                    if (blocked != null && (blocked(neighbor) ||
                        (dir >= WalkableGrid.StraightDirections &&
                        (blocked(new Tile(neighbor.X, tile.Y)) || blocked(new Tile(tile.X, neighbor.Y)))))) continue;
                    int next = _grid.Index(neighbor);
                    if (_closedStamp[next] == _search) continue;

                    int g = node.G + (dir < WalkableGrid.StraightDirections ? StraightCost : DiagonalCost);
                    if (_openStamp[next] == _search && g >= _g[next]) continue; // 같으면 먼저 찾은 경로 유지
                    Open(next, g, node.Index, goal);
                }
            }
            return null;
        }

        /// <summary>
        /// 출발 칸에서 모든 칸까지 걷는 비용(다익스트라, FindPath와 같은 이동 규칙·비용). 닿지 않는 칸은 −1.
        /// 자리 고르기(15.3)가 후보 자리마다 길을 찾지 않고 한 번에 거리를 본다.
        /// </summary>
        public int[] CostField(Tile start)
        {
            var cost = new int[_grid.Width * _grid.Height];
            for (int i = 0; i < cost.Length; i++) cost[i] = -1;
            if (!_grid.IsWalkable(start)) return cost;
            _search++;
            _sequence = 0;
            _heap.Clear();
            int s = _grid.Index(start);
            _openStamp[s] = _search; _g[s] = 0;
            Push(new Node(0, 0, _sequence++, 0, s));
            while (_heap.Count > 0)
            {
                var node = Pop();
                if (_closedStamp[node.Index] == _search || node.G != _g[node.Index]) continue;
                _closedStamp[node.Index] = _search;
                cost[node.Index] = node.G;
                var tile = _grid.At(node.Index);
                for (int dir = 0; dir < WalkableGrid.Directions.Count; dir++)
                {
                    if (!_grid.CanStep(tile, dir)) continue;
                    var d = WalkableGrid.Directions[dir];
                    int next = _grid.Index(new Tile(tile.X + d.X, tile.Y + d.Y));
                    if (_closedStamp[next] == _search) continue;
                    int g = node.G + (dir < WalkableGrid.StraightDirections ? StraightCost : DiagonalCost);
                    if (_openStamp[next] == _search && g >= _g[next]) continue;
                    _openStamp[next] = _search; _g[next] = g;
                    Push(new Node(g, 0, _sequence++, g, next));
                }
            }
            return cost;
        }

        /// <summary>경로 비용(정수). 출발 칸에서 path를 따라간 비용.</summary>
        public static int Cost(Tile start, IReadOnlyList<Tile> path)
        {
            int cost = 0;
            var prev = start;
            foreach (var t in path)
            {
                cost += prev.X != t.X && prev.Y != t.Y ? DiagonalCost : StraightCost;
                prev = t;
            }
            return cost;
        }

        void Open(int index, int g, int parent, Tile goal)
        {
            _openStamp[index] = _search;
            _g[index] = g;
            _parent[index] = parent;
            int h = Heuristic(_grid.At(index), goal);
            Push(new Node(g + h, h, _sequence++, g, index));
        }

        List<Tile> Build(int goalIndex)
        {
            var path = new List<Tile>();
            for (int i = goalIndex; _parent[i] >= 0; i = _parent[i]) path.Add(_grid.At(i));
            path.Reverse();
            return path;
        }

        // ---------- 이진 힙 ----------

        void Push(Node node)
        {
            _heap.Add(node);
            int i = _heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (!_heap[i].Before(_heap[p])) break;
                (_heap[i], _heap[p]) = (_heap[p], _heap[i]);
                i = p;
            }
        }

        Node Pop()
        {
            var top = _heap[0];
            int last = _heap.Count - 1;
            _heap[0] = _heap[last];
            _heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < _heap.Count && _heap[l].Before(_heap[m])) m = l;
                if (r < _heap.Count && _heap[r].Before(_heap[m])) m = r;
                if (m == i) break;
                (_heap[i], _heap[m]) = (_heap[m], _heap[i]);
                i = m;
            }
            return top;
        }
    }
}
