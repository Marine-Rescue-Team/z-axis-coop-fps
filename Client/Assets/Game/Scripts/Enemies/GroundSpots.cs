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

        /// <summary>
        /// center 둘레의 원들에서 반지름 radius, 높이 height인 몸이 설 자리를 count개까지 고른다(먼저 비운다).
        /// 앞(forward)부터, 안쪽 원부터 고른다. NavMesh가 없으면(개발 씬 등) 바닥이 평평하다고 보고 고른다.
        /// 빈자리가 모자라면 있는 만큼만 담는다.
        /// </summary>
        public static void Find(Vector3 center, Vector3 forward, float firstDistance, float radius, float height, int count,
            List<Vector3> results)
        {
            const int rings = 4;
            results.Clear();
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var spacing = radius * 2f + 0.3f;
            var onNavMesh = NavMesh.SamplePosition(center, out var start, SampleDistance, NavMesh.AllAreas);
            for (var ring = 0; ring < rings && results.Count < count; ring++)
            {
                var distance = firstDistance + ring * spacing;
                var slots = Mathf.Max(1, Mathf.FloorToInt(2f * Mathf.PI * distance / spacing));
                for (var slot = 0; slot < slots && results.Count < count; slot++)
                {
                    var spot = center + Quaternion.Euler(0f, 360f * slot / slots, 0f) * forward * distance;
                    if (onNavMesh)
                    {
                        // 곧장 가는 길이 벽이나 난간에서 끊기면 그 방향은 쓰지 않는다. 층이 다른 바닥도 여기서 걸러진다.
                        if (NavMesh.Raycast(start.position, spot, out var hit, NavMesh.AllAreas)
                            && Flat(hit.position - spot).magnitude > ReachTolerance)
                        {
                            continue;
                        }

                        if (!NavMesh.SamplePosition(hit.position, out var ground, SampleDistance, NavMesh.AllAreas))
                        {
                            continue;
                        }

                        spot = ground.position;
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

        private static Vector3 Flat(Vector3 value)
        {
            value.y = 0f;
            return value;
        }
    }
}
