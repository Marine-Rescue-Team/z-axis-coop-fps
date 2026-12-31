using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 정해진 진입 경로(#362)를 어디까지 지났는지. 움직이지 않고, 지금 향할 점만 고른다.
    /// 밀려나거나 몸으로 막혀 돌아가도 남은 점은 그대로라 원래 길로 돌아온다. 다음다음 점까지 밀려 갔으면 앞의 점으로 되돌아가지 않는다.
    /// </summary>
    internal sealed class RouteProgress
    {
        /// <summary>점에 이 수평 거리(m) 안으로 오면 지난 것으로 본다. 여럿이 한 점에 몰려도 서로 막지 않을 만큼.</summary>
        public const float ReachDistance = 1.5f;

        /// <summary>높이가 이만큼(m) 넘게 다르면 다른 층이라 지난 것으로 보지 않는다.</summary>
        public const float ReachHeight = 1.5f;

        /// <summary>점까지 갈 길이 없는 채로 이 시간(초)이 지나면 그 점을 건너뛴다. 갇힌 적이 거점에 오지 못하는 일이 없게 한다.</summary>
        public const float GiveUpTime = 1f;

        private Vector3[] points = Array.Empty<Vector3>();
        private int next;
        private float unreachableTime;

        /// <summary>아직 지나지 않은 점의 수. 0이면 거점으로 간다.</summary>
        public int Remaining => points.Length - next;

        /// <summary>경로를 처음부터 시작한다. null이면 점이 없다(가장 짧은 길).</summary>
        public void Begin(IReadOnlyList<Vector3> route)
        {
            points = Array.Empty<Vector3>();
            next = 0;
            unreachableTime = 0f;
            if (route == null || route.Count == 0)
            {
                return;
            }

            points = new Vector3[route.Count];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = route[i];
            }
        }

        /// <summary>지난 점을 넘기고 지금 향할 곳을 돌려준다. 남은 점이 없으면 goal.</summary>
        public Vector3 Advance(Vector3 position, Vector3 goal)
        {
            while (next < points.Length)
            {
                if (next + 1 < points.Length && IsReached(points[next + 1], position))
                {
                    MoveTo(next + 2);
                }
                else if (IsReached(points[next], position))
                {
                    MoveTo(next + 1);
                }
                else
                {
                    return points[next];
                }
            }

            return goal;
        }

        /// <summary>Advance가 준 곳으로 길을 찾은 결과를 알린다.</summary>
        public void Report(bool unreachable, float deltaTime)
        {
            if (!unreachable || Remaining == 0)
            {
                unreachableTime = 0f;
                return;
            }

            unreachableTime += deltaTime > 0f ? deltaTime : 0f;
            if (unreachableTime >= GiveUpTime)
            {
                MoveTo(next + 1);
            }
        }

        private void MoveTo(int index)
        {
            next = index;
            unreachableTime = 0f;
        }

        private static bool IsReached(Vector3 point, Vector3 position)
        {
            var dx = point.x - position.x;
            var dz = point.z - position.z;
            return dx * dx + dz * dz <= ReachDistance * ReachDistance && Mathf.Abs(point.y - position.y) <= ReachHeight;
        }
    }
}
