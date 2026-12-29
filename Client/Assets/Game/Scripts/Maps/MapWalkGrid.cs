using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 배치 데이터만으로 어림한 "적이 걸을 수 있는 자리"와 그 위의 가장 짧은 길(#362). 편집 창이 진입 경로를 그리고 검사기가
    /// 갈 수 없는 경로를 찾는 데 쓴다. 게임에서 쓰는 길(NavMesh)은 플레이를 시작할 때 맵 프리팹으로 굽기 때문에 편집 중에는 없다.
    /// 몸 반지름과 오를 수 있는 턱은 NavMesh 설정(ProjectSettings/NavMeshAreas)과 같은 값이고, 둘이 맞는지는 테스트가 본다.
    /// 한 자리에 바닥은 하나다(FloorAt). 층 아래로 지나는 길은 이 맵에 없다.
    /// </summary>
    internal sealed class MapWalkGrid
    {
        /// <summary>칸 한 변(m).</summary>
        public const float CellSize = 0.25f;

        /// <summary>벽·물체·낭떠러지에서 이만큼(m) 떨어져야 걸을 수 있다. NavMesh의 agentRadius.</summary>
        public const float BodyRadius = 0.5f;

        /// <summary>오르내릴 수 있는 턱(m). NavMesh의 agentClimb.</summary>
        public const float ClimbHeight = 0.3f;

        // 거점 벽에서 이 거리(m) 안에 닿으면 거점에 온 것으로 본다.
        private const float GateReach = 1f;

        private static readonly float Diagonal = Mathf.Sqrt(2f);

        private readonly int columns;
        private readonly int rows;
        private readonly float[] heights;
        private readonly bool[] walkable;
        private readonly MapRect gate;
        private readonly float gateFloor;

        public MapWalkGrid(MapLayout layout)
        {
            columns = Mathf.Max(1, Mathf.CeilToInt(layout.Width / CellSize));
            rows = Mathf.Max(1, Mathf.CeilToInt(layout.Depth / CellSize));
            heights = new float[columns * rows];
            walkable = new bool[columns * rows];
            gate = layout.Gate;
            gateFloor = layout.FloorAt(gate.CenterX, gate.CenterY);

            for (var index = 0; index < heights.Length; index++)
            {
                var center = Center(index);
                heights[index] = layout.FloorAt(center.x, center.y);
                walkable[index] = center.x >= BodyRadius && center.y >= BodyRadius
                    && center.x <= layout.Width - BodyRadius && center.y <= layout.Depth - BodyRadius;
            }

            BlockLedges();
            Block(new MapFootprint(layout.Gate, 0f), false);
            Block(new MapFootprint(layout.TreeTrunk, 0f), true);
            foreach (var railing in layout.Railings)
            {
                Block(new MapFootprint(railing.Area, 0f), false);
            }

            foreach (var prop in layout.Props)
            {
                // 컨베이어 판은 턱보다 낮으면 올라선다. 더 높으면 다른 물체처럼 돌아가야 한다.
                if (prop.Kind != PropKind.Conveyor || prop.Height > ClimbHeight)
                {
                    Block(prop.Footprint, prop.Kind == PropKind.IcePillar);
                }

                if (prop.Kind == PropKind.Conveyor)
                {
                    Block(layout.ConveyorPanel(prop), false);
                }
            }
        }

        public bool IsWalkable(Vector2 plan)
        {
            return TryIndex(plan, out var index) && walkable[index];
        }

        /// <summary>from에서 to까지 가장 짧은 길(양 끝 포함). 두 자리 가운데 하나라도 걸을 수 없거나 이어지지 않으면 null.</summary>
        public List<Vector2> FindPath(Vector2 from, Vector2 to)
        {
            if (!TryIndex(to, out var goal) || !walkable[goal])
            {
                return null;
            }

            var path = Search(from, index => index == goal, index => Vector2.Distance(Center(index), Center(goal)));
            if (path != null)
            {
                path[path.Count - 1] = to;
            }

            return path;
        }

        /// <summary>from에서 거점 벽 앞까지 가장 짧은 길. 이어지지 않으면 null.</summary>
        public List<Vector2> FindPathToGate(Vector2 from)
        {
            return Search(from,
                index => DistanceToGate(Center(index)) <= GateReach && Mathf.Abs(heights[index] - gateFloor) <= ClimbHeight,
                index => Mathf.Max(0f, DistanceToGate(Center(index)) - GateReach));
        }

        // ---- 칸 만들기 ----

        // 이웃 칸과 높이가 ClimbHeight보다 많이 다르면 그 사이가 벽(낭떠러지)이다. 벽은 두 칸 가운데의 사이에 있으므로,
        // 벽에 닿은 칸과 그 둘레 한 칸(가운데가 벽에서 0.125m, 0.375m)이 BodyRadius 안이다.
        private void BlockLedges()
        {
            var edges = new List<int>();
            for (var index = 0; index < heights.Length; index++)
            {
                var column = index % columns;
                if (column + 1 < columns && IsLedge(index, index + 1))
                {
                    edges.Add(index);
                    edges.Add(index + 1);
                }

                if (index + columns < heights.Length && IsLedge(index, index + columns))
                {
                    edges.Add(index);
                    edges.Add(index + columns);
                }
            }

            foreach (var index in edges)
            {
                var column = index % columns;
                var row = index / columns;
                for (var y = Mathf.Max(0, row - 1); y <= Mathf.Min(rows - 1, row + 1); y++)
                {
                    for (var x = Mathf.Max(0, column - 1); x <= Mathf.Min(columns - 1, column + 1); x++)
                    {
                        walkable[y * columns + x] = false;
                    }
                }
            }
        }

        private bool IsLedge(int a, int b) => Mathf.Abs(heights[a] - heights[b]) > ClimbHeight;

        private void Block(MapFootprint footprint, bool round)
        {
            var bounds = footprint.Bounds;
            var minColumn = Mathf.Max(0, Mathf.FloorToInt((bounds.MinX - BodyRadius) / CellSize));
            var maxColumn = Mathf.Min(columns - 1, Mathf.CeilToInt((bounds.MaxX + BodyRadius) / CellSize));
            var minRow = Mathf.Max(0, Mathf.FloorToInt((bounds.MinY - BodyRadius) / CellSize));
            var maxRow = Mathf.Min(rows - 1, Mathf.CeilToInt((bounds.MaxY + BodyRadius) / CellSize));
            var center = new Vector2(footprint.CenterX, footprint.CenterY);
            for (var row = minRow; row <= maxRow; row++)
            {
                for (var column = minColumn; column <= maxColumn; column++)
                {
                    var index = row * columns + column;
                    var at = Center(index);
                    var distance = round
                        ? Vector2.Distance(at, center) - footprint.Area.SizeX * 0.5f
                        : footprint.DistanceTo(at.x, at.y);
                    if (distance < BodyRadius)
                    {
                        walkable[index] = false;
                    }
                }
            }
        }

        private Vector2 Center(int index)
        {
            return new Vector2((index % columns + 0.5f) * CellSize, (index / columns + 0.5f) * CellSize);
        }

        private bool TryIndex(Vector2 plan, out int index)
        {
            var column = Mathf.FloorToInt(plan.x / CellSize);
            var row = Mathf.FloorToInt(plan.y / CellSize);
            index = row * columns + column;
            return column >= 0 && row >= 0 && column < columns && row < rows;
        }

        private float DistanceToGate(Vector2 at)
        {
            var dx = Mathf.Max(0f, Mathf.Max(gate.MinX - at.x, at.x - gate.MaxX));
            var dy = Mathf.Max(0f, Mathf.Max(gate.MinY - at.y, at.y - gate.MaxY));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // ---- 길 찾기(A*) ----

        private List<Vector2> Search(Vector2 from, Func<int, bool> isGoal, Func<int, float> remaining)
        {
            if (!TryIndex(from, out var start) || !walkable[start])
            {
                return null;
            }

            var cost = new float[heights.Length];
            var previous = new int[heights.Length];
            var closed = new bool[heights.Length];
            for (var i = 0; i < cost.Length; i++)
            {
                cost[i] = float.PositiveInfinity;
                previous[i] = -1;
            }

            var open = new Heap();
            cost[start] = 0f;
            open.Push(remaining(start), start);
            while (open.TryPop(out var index))
            {
                if (closed[index])
                {
                    continue;
                }

                if (isGoal(index))
                {
                    return Straighten(Trace(previous, index), from);
                }

                closed[index] = true;
                var column = index % columns;
                var row = index / columns;
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var x = column + dx;
                        var y = row + dy;
                        if ((dx == 0 && dy == 0) || x < 0 || y < 0 || x >= columns || y >= rows)
                        {
                            continue;
                        }

                        var next = y * columns + x;
                        // 대각선은 양옆 칸도 걸을 수 있어야 한다(모서리를 뚫고 지나가지 않게).
                        if (closed[next] || !CanStep(index, next)
                            || (dx != 0 && dy != 0 && !(CanStep(index, row * columns + x) && CanStep(index, y * columns + column))))
                        {
                            continue;
                        }

                        var reached = cost[index] + CellSize * (dx != 0 && dy != 0 ? Diagonal : 1f);
                        if (reached < cost[next])
                        {
                            cost[next] = reached;
                            previous[next] = index;
                            open.Push(reached + remaining(next), next);
                        }
                    }
                }
            }

            return null;
        }

        private bool CanStep(int from, int to) => walkable[to] && !IsLedge(from, to);

        private List<Vector2> Trace(int[] previous, int last)
        {
            var points = new List<Vector2>();
            for (var index = last; index >= 0; index = previous[index])
            {
                points.Add(Center(index));
            }

            points.Reverse();
            return points;
        }

        // 칸을 따라 꺾인 길을, 곧장 갈 수 있는 데까지 곧게 편다.
        private List<Vector2> Straighten(List<Vector2> points, Vector2 from)
        {
            points[0] = from;
            var result = new List<Vector2> { from };
            var anchor = 0;
            for (var i = 2; i < points.Count; i++)
            {
                if (!CanWalkStraight(points[anchor], points[i]))
                {
                    anchor = i - 1;
                    result.Add(points[anchor]);
                }
            }

            if (points.Count > 1)
            {
                result.Add(points[points.Count - 1]);
            }
            else
            {
                result.Add(from);
            }

            return result;
        }

        private bool CanWalkStraight(Vector2 from, Vector2 to)
        {
            var steps = Mathf.CeilToInt(Vector2.Distance(from, to) / (CellSize * 0.5f));
            TryIndex(from, out var last);
            for (var i = 1; i <= steps; i++)
            {
                if (!TryIndex(Vector2.Lerp(from, to, (float)i / steps), out var index) || !walkable[index]
                    || IsLedge(last, index))
                {
                    return false;
                }

                last = index;
            }

            return true;
        }

        /// <summary>값이 작은 것부터 꺼내는 이진 힙(.NET Standard 2.1에는 PriorityQueue가 없다).</summary>
        private sealed class Heap
        {
            private readonly List<(float Key, int Value)> items = new List<(float Key, int Value)>();

            public void Push(float key, int value)
            {
                items.Add((key, value));
                var i = items.Count - 1;
                while (i > 0 && items[(i - 1) / 2].Key > items[i].Key)
                {
                    Swap(i, (i - 1) / 2);
                    i = (i - 1) / 2;
                }
            }

            public bool TryPop(out int value)
            {
                if (items.Count == 0)
                {
                    value = -1;
                    return false;
                }

                value = items[0].Value;
                items[0] = items[items.Count - 1];
                items.RemoveAt(items.Count - 1);
                var i = 0;
                while (true)
                {
                    var smallest = i;
                    for (var child = i * 2 + 1; child <= i * 2 + 2 && child < items.Count; child++)
                    {
                        if (items[child].Key < items[smallest].Key)
                        {
                            smallest = child;
                        }
                    }

                    if (smallest == i)
                    {
                        return true;
                    }

                    Swap(i, smallest);
                    i = smallest;
                }
            }

            private void Swap(int a, int b)
            {
                (items[a], items[b]) = (items[b], items[a]);
            }
        }
    }
}
