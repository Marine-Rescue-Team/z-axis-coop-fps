using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 썰매(#356)가 바닥을 따라 곧게 가는 길. 벽, 난간, 올라설 수 없는 단차 앞에서 끝나고(부딪힘), 바닥이 끊기는 가장자리에서도
    /// 끝난다(부딪힘이 아님). 계단과 경사는 따라간다. 상자, 거점, 유닛은 보지 않는다(움직이거나 없어지므로 지나가며 본다).
    /// 바뀌지 않는 지형만 보므로 서버와 클라가 같은 시작점과 방향으로 같은 길을 얻는다.
    /// </summary>
    public sealed class SledPath
    {
        /// <summary>썰매가 벽과 상자에 닿는 판정의 반지름과 바닥에서 중심까지 높이, m.</summary>
        internal const float BodyRadius = 0.5f;
        internal const float BodyHeight = 0.9f;

        private const float StepLength = 0.5f;
        private const float MaxRise = 0.6f;
        private const float MaxDrop = 1f;

        private static RaycastHit[] hits = new RaycastHit[32];

        private readonly List<Vector3> points = new List<Vector3>();

        /// <summary>바닥 위의 점들. 이웃한 점의 수평 거리는 StepLength 이하다.</summary>
        public IReadOnlyList<Vector3> Points => points;

        /// <summary>길의 수평 길이, m.</summary>
        public float Length { get; private set; }

        /// <summary>벽이나 단차에 부딪혀 끝나는 길인지. 끝까지 갔거나 바닥이 끊겨 끝났으면 false.</summary>
        public bool EndsAtWall { get; private set; }

        public Vector3 Direction { get; private set; } = Vector3.forward;

        /// <summary>start에서 direction(수평으로 편다) 쪽으로 distance만큼 가는 길로 바꾼다.</summary>
        public void Build(Vector3 start, Vector3 direction, float distance)
        {
            direction.y = 0f;
            Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            points.Clear();
            Length = 0f;
            EndsAtWall = false;
            var current = start;
            points.Add(current);
            while (Length < distance - 1e-3f)
            {
                var length = Mathf.Min(StepLength, distance - Length);
                var next = current + Direction * length;
                var grounded = FindGround(next, out var ground);

                // 오르막은 걸리지 않게 다음 바닥 높이로 기울여 본다. 내려갈 때와 바닥이 없을 때(벽 속이거나 가장자리)는 곧게 본다.
                // 내려가며 기울이면 낮은 턱의 모서리를 벽으로 잘못 본다.
                var target = grounded && ground.y > current.y ? ground : next;
                if (IsBlocked(current, target, out var free))
                {
                    if (free > 0.01f)
                    {
                        Add(Vector3.Lerp(current, target, free), length * free);
                    }

                    EndsAtWall = true;
                    return;
                }

                if (!grounded)
                {
                    return;
                }

                Add(ground, length);
                current = ground;
            }
        }

        /// <summary>시작에서 수평으로 travelled만큼 간 자리. 길보다 길면 끝.</summary>
        public Vector3 PointAt(float travelled)
        {
            if (!(travelled > 0f))
            {
                return points[0];
            }

            for (var index = 1; index < points.Count; index++)
            {
                var length = Flat(points[index] - points[index - 1]);
                if (travelled <= length)
                {
                    return Vector3.Lerp(points[index - 1], points[index], length > 0f ? travelled / length : 1f);
                }

                travelled -= length;
            }

            return points[points.Count - 1];
        }

        private void Add(Vector3 point, float length)
        {
            points.Add(point);
            Length += length;
        }

        private static float Flat(Vector3 step)
        {
            step.y = 0f;
            return step.magnitude;
        }

        private static bool FindGround(Vector3 point, out Vector3 ground)
        {
            var origin = point + Vector3.up * MaxRise;
            ground = point;
            var nearest = float.PositiveInfinity;
            var count = Cast(origin, 0f, Vector3.down, MaxRise + MaxDrop);
            for (var index = 0; index < count; index++)
            {
                if (hits[index].distance < nearest && LineOfSight.IsWall(hits[index].collider))
                {
                    nearest = hits[index].distance;
                    ground = origin + Vector3.down * nearest;
                }
            }

            Array.Clear(hits, 0, count);
            return !float.IsPositiveInfinity(nearest);
        }

        private static bool IsBlocked(Vector3 from, Vector3 to, out float free)
        {
            var step = to - from;
            var distance = step.magnitude;
            var nearest = float.PositiveInfinity;
            var center = from + Vector3.up * BodyHeight;
            var count = Cast(center, BodyRadius, step / distance, distance);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];
                if (!LineOfSight.IsWall(hit.collider))
                {
                    continue;
                }

                // 처음부터 닿아 있으면 앞을 막을 때만 벽이다. 방금 내려온 턱이나 옆에 스친 벽은 아니다.
                var reach = hit.distance;
                if (!(reach > 0f))
                {
                    if (!hit.collider.Raycast(new Ray(center, step / distance), out var ahead, distance + BodyRadius))
                    {
                        continue;
                    }

                    reach = Mathf.Max(0f, ahead.distance - BodyRadius);
                }

                nearest = Mathf.Min(nearest, reach);
            }

            Array.Clear(hits, 0, count);
            free = Mathf.Clamp01(nearest / distance);
            return !float.IsPositiveInfinity(nearest);
        }

        private static int Cast(Vector3 origin, float radius, Vector3 direction, float distance)
        {
            while (true)
            {
                var count = radius > 0f
                    ? Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, LineOfSight.Layers,
                        QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(origin, direction, hits, distance, LineOfSight.Layers,
                        QueryTriggerInteraction.Ignore);
                if (count < hits.Length)
                {
                    return count;
                }

                Array.Resize(ref hits, hits.Length * 2);
            }
        }
    }
}
