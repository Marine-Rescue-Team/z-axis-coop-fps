using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 입구 하나에서 거점까지 적이 가는 길(#362). 나오는 자리 → 경로 점들(Entrance.Path) → 거점을 구간으로 나눠,
    /// 구간마다 가장 짧은 길을 담는다. 구간 i는 i번째 경로 점에서 끝나고 마지막 구간은 거점에서 끝난다.
    /// 배치 데이터로 어림한 길이라(MapWalkGrid) 게임의 길과 모양이 조금 다를 수 있다.
    /// </summary>
    public sealed class MapEntranceRoute
    {
        internal MapEntranceRoute(MapLayout layout, MapWalkGrid grid, Entrance entrance)
        {
            Entrance = entrance;
            // 나오는 자리가 입구 안쪽(맵 밖)까지 들어가 있어도 된다. 거기서는 곧장 나오므로 맵 안의 첫 자리에서 잰다.
            var start = Mathf.Min(layout.EntranceSpawnX, layout.Width - MapWalkGrid.BodyRadius - MapWalkGrid.CellSize);
            var stops = new List<Vector2> { new Vector2(start, entrance.CenterY) };
            stops.AddRange(entrance.Path);
            var legs = new List<IReadOnlyList<Vector2>>();
            var straight = new List<bool>();
            for (var i = 0; i < stops.Count; i++)
            {
                var last = i == stops.Count - 1;
                var path = last ? grid.FindPathToGate(stops[i]) : grid.FindPath(stops[i], stops[i + 1]);
                straight.Add(path == null);
                legs.Add(path ?? new List<Vector2>
                {
                    stops[i], last ? new Vector2(layout.Gate.MaxX, layout.Gate.CenterY) : stops[i + 1],
                });
            }

            Legs = legs;
            brokenLegs = straight;
            BlockedPoints = Enumerable.Range(0, entrance.Path.Count).Where(i => !grid.IsWalkable(entrance.Path[i])).ToList();
        }

        private readonly List<bool> brokenLegs;

        public Entrance Entrance { get; }

        /// <summary>구간마다 지나는 점들. 갈 수 없는 구간은 양 끝을 곧게 이은 선이다.</summary>
        public IReadOnlyList<IReadOnlyList<Vector2>> Legs { get; }

        /// <summary>벽·물체·낭떠러지에 걸려 적이 설 수 없는 경로 점의 번호(0부터).</summary>
        public IReadOnlyList<int> BlockedPoints { get; }

        /// <summary>그 구간으로는 갈 수 없다.</summary>
        public bool IsBroken(int leg) => brokenLegs[leg];

        /// <summary>끝까지 갈 수 있다.</summary>
        public bool IsComplete => !brokenLegs.Contains(true);

        /// <summary>평면도에서 잰 길이(m). 계단의 높이는 넣지 않는다.</summary>
        public float Length => Legs.Sum(leg => Enumerable.Range(1, leg.Count - 1).Sum(i => Vector2.Distance(leg[i - 1], leg[i])));

        /// <summary>plan에 새 경로 점을 넣을 차례(Entrance.Path의 번호). 가장 가까운 구간 안이다.</summary>
        public int InsertIndexAt(Vector2 plan)
        {
            var best = 0;
            var bestDistance = float.PositiveInfinity;
            for (var leg = 0; leg < Legs.Count; leg++)
            {
                for (var i = 1; i < Legs[leg].Count; i++)
                {
                    var distance = MapPolygon.DistanceToEdges(plan, new[] { Legs[leg][i - 1], Legs[leg][i] });
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = leg;
                    }
                }
            }

            return best;
        }

        /// <summary>가장 긴 구간의 번호와 그 가운데 자리. 새 경로 점을 처음 놓을 자리다.</summary>
        public (int Index, Vector2 Plan) MiddleOfLongestLeg()
        {
            var lengths = Legs.Select(leg => Enumerable.Range(1, leg.Count - 1).Sum(i => Vector2.Distance(leg[i - 1], leg[i])))
                .ToList();
            var index = lengths.IndexOf(lengths.Max());
            var left = lengths[index] * 0.5f;
            var points = Legs[index];
            for (var i = 1; i < points.Count; i++)
            {
                var length = Vector2.Distance(points[i - 1], points[i]);
                if (length >= left && length > 0f)
                {
                    return (index, Vector2.Lerp(points[i - 1], points[i], left / length));
                }

                left -= length;
            }

            return (index, points[points.Count - 1]);
        }
    }
}
