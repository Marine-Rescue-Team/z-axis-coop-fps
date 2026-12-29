using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Enemies
{
    /// <summary>보스가 무언가를 내려놓을 자리를 고른다. 걸어갈 수 있고 비어 있는, 가운데에서 곧장 이어진 바닥만 쓴다.</summary>
    public static class GroundSpots
    {
        // 바닥, 경사, 계단에 닿은 것을 막힌 것으로 보지 않게 몸 아래를 이만큼 띄워 본다, m.
        private const float GroundClearance = 0.35f;
        private const float SampleDistance = 2f;
        private const float ReachTolerance = 0.05f;

        // 바닥을 찾다 옆으로 밀려도 되는 거리, m. 경사에서는 가장 가까운 바닥이 조금 옆이다. 크면 벽 너머로 넘어간다.
        private const float MaxShift = 0.6f;

        /// <summary>
        /// center 둘레의 원들에서 반지름 radius, 높이 height인 몸이 설 자리를 count개까지 고른다(먼저 비운다).
        /// 앞(forward)부터, 안쪽 원부터 고른다. NavMesh가 없으면(개발 씬 등) 바로 아래에 바닥이 있는 자리를 고른다.
        /// 빈자리가 모자라면 있는 만큼만 담는다.
        /// </summary>
        public static void Find(Vector3 center, Vector3 forward, float firstDistance, float radius, float height, int count,
            List<Vector3> results)
        {
            const int rings = 6;
            results.Clear();
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var spacing = radius * 2f + 0.3f;
            var onNavMesh = NavMesh.SamplePosition(center, out var start, SampleDistance, NavMesh.AllAreas);
            var origin = onNavMesh ? start.position : center;
            for (var ring = 0; ring < rings && results.Count < count; ring++)
            {
                var distance = firstDistance + ring * spacing;
                var slots = Mathf.Max(1, Mathf.FloorToInt(2f * Mathf.PI * distance / spacing));
                for (var slot = 0; slot < slots && results.Count < count; slot++)
                {
                    var spot = origin + Quaternion.Euler(0f, 360f * slot / slots, 0f) * forward * distance;
                    if (onNavMesh)
                    {
                        // 찾은 바닥까지 곧장 가는 길이 벽이나 난간에서 끊기면 쓰지 않는다. 이어지지 않은 다른 층도 여기서 걸러진다.
                        if (!NavMesh.SamplePosition(spot, out var ground, SampleDistance, NavMesh.AllAreas)
                            || Flat(ground.position - spot).magnitude > MaxShift
                            || (NavMesh.Raycast(start.position, ground.position, out var hit, NavMesh.AllAreas)
                                && Flat(hit.position - ground.position).magnitude > ReachTolerance))
                        {
                            continue;
                        }

                        spot = ground.position;
                    }
                    else if (!Physics.Raycast(spot + Vector3.up * GroundClearance, Vector3.down, 1f, Physics.AllLayers,
                                 QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    if (IsTaken(results, spot, radius))
                    {
                        continue;
                    }

                    var bottom = spot + Vector3.up * (radius + GroundClearance);
                    var top = spot + Vector3.up * Mathf.Max(radius + GroundClearance, height - radius);
                    if (!Physics.CheckCapsule(bottom, top, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                    {
                        results.Add(spot);
                    }
                }
            }
        }

        private static bool IsTaken(List<Vector3> spots, Vector3 spot, float radius)
        {
            foreach (var other in spots)
            {
                if ((other - spot).sqrMagnitude < 4f * radius * radius)
                {
                    return true;
                }
            }

            return false;
        }

        private static Vector3 Flat(Vector3 value)
        {
            value.y = 0f;
            return value;
        }
    }
}
