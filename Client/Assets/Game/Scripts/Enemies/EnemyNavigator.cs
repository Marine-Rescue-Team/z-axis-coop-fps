using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Enemies
{
    /// <summary>
    /// 적의 길찾기. 목적지까지 NavMesh 길을 주기적으로 다시 구하고, 다음 모퉁이를 향한 수평 방향을 돌려준다.
    /// NavMesh가 없거나 길을 못 찾으면 목적지로 곧장 향한다.
    /// 움직이지는 않는다. 방향은 부르는 쪽이 UnitMotorDriver.SetIntent로 넣는다(NavMeshAgent를 쓰지 않는다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyNavigator : MonoBehaviour
    {
        [Tooltip("길을 다시 구하는 간격, 초.")]
        [SerializeField, Min(0.01f)] private float repathInterval = 0.3f;

        [Tooltip("모퉁이에 이 수평 거리(m) 안으로 들어오면 지난 것으로 보고 다음 모퉁이로 간다.")]
        [SerializeField, Min(0f)] private float cornerReachDistance = 0.3f;

        [Tooltip("출발점과 목적지에서 가장 가까운 NavMesh 지점을 찾는 반경(m). 이보다 멀면 길이 없는 것으로 본다.")]
        [SerializeField, Min(0.01f)] private float navMeshSampleDistance = 2f;

        [Tooltip("목적지가 이 수평 거리(m)보다 많이 바뀌면 간격을 기다리지 않고 바로 길을 다시 구한다.")]
        [SerializeField, Min(0f)] private float destinationChangeDistance = 1f;

        private const int MaxCorners = 32;

        private readonly Vector3[] corners = new Vector3[MaxCorners];
        private int cornerCount;
        private NavMeshPath path;
        private bool hasRequested;
        private float repathRemaining;
        private Vector3 requestedDestination;

        /// <summary>지금 따라가는 NavMesh 길이 있는지. 없으면 Steer는 곧장 목적지로 향한다.</summary>
        public bool HasPath => cornerCount >= 2;

        /// <summary>
        /// 이번 스텝에 갈 수평 방향(길이 1, 또는 이미 목적지 위면 0)을 돌려준다. 매 스텝 부른다.
        /// deltaTime이 0 이하나 NaN이면 재계산 간격만 흐르지 않는다.
        /// </summary>
        public Vector3 Steer(Vector3 position, Vector3 destination, float deltaTime)
        {
            if (deltaTime > 0f)
            {
                repathRemaining -= deltaTime;
            }

            var destinationMoved = HorizontalSqrDistance(destination, requestedDestination)
                                   > destinationChangeDistance * destinationChangeDistance;
            if (!hasRequested || repathRemaining <= 0f || destinationMoved)
            {
                if (path == null)
                {
                    path = new NavMeshPath();
                }

                cornerCount = CalculatePath(position, destination, navMeshSampleDistance, path, corners);
                hasRequested = true;
                requestedDestination = destination;
                repathRemaining = repathInterval;
            }

            if (TryPickNextCorner(corners, cornerCount, position, cornerReachDistance, out var corner))
            {
                return HorizontalDirection(position, corner);
            }

            return HorizontalDirection(position, destination);
        }

        /// <summary>따라가던 길을 버린다. 다음 Steer에서 바로 다시 구한다. 풀에서 꺼낼 때 부른다.</summary>
        public void ResetPath()
        {
            cornerCount = 0;
            hasRequested = false;
            repathRemaining = 0f;
            if (path != null)
            {
                path.ClearCorners();
            }
        }

        /// <summary>
        /// from에서 to까지 NavMesh 길을 구해 모퉁이를 results에 담고 개수를 돌려준다(첫 모퉁이는 출발점).
        /// 두 점 근처(sampleDistance 안)에 NavMesh가 없거나 길이 없으면 0. 끝까지 못 가는 길(PathPartial)은 갈 수 있는 데까지 담는다.
        /// results보다 모퉁이가 많으면 앞에서부터 담을 수 있는 만큼만 담는다.
        /// </summary>
        public static int CalculatePath(Vector3 from, Vector3 to, float sampleDistance, NavMeshPath path,
            Vector3[] results)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            if (!NavMesh.SamplePosition(from, out var fromHit, sampleDistance, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(to, out var toHit, sampleDistance, NavMesh.AllAreas))
            {
                return 0;
            }

            if (!NavMesh.CalculatePath(fromHit.position, toHit.position, NavMesh.AllAreas, path)
                || path.status == NavMeshPathStatus.PathInvalid)
            {
                return 0;
            }

            var count = path.GetCornersNonAlloc(results);
            return count >= 2 ? count : 0;
        }

        /// <summary>
        /// 다음에 향할 모퉁이를 고른다. 순수 함수.
        /// corners[0]은 출발점이라 건너뛰고, position에서 수평 거리가 reachDistance보다 먼 첫 모퉁이를 고른다.
        /// 남은 모퉁이가 모두 가까우면(길 끝에 다 왔으면) false.
        /// </summary>
        public static bool TryPickNextCorner(IReadOnlyList<Vector3> corners, int count, Vector3 position,
            float reachDistance, out Vector3 corner)
        {
            corner = default;
            if (corners == null)
            {
                return false;
            }

            var limit = Math.Min(count, corners.Count);
            var reachSqr = reachDistance * reachDistance;
            for (var i = 1; i < limit; i++)
            {
                if (HorizontalSqrDistance(corners[i], position) > reachSqr)
                {
                    corner = corners[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>from에서 to로 향하는 수평 단위 방향. 수평으로 거의 같은 점이면 0. 순수 함수.</summary>
        public static Vector3 HorizontalDirection(Vector3 from, Vector3 to)
        {
            var offset = to - from;
            offset.y = 0f;
            return offset.sqrMagnitude > 1e-8f ? offset.normalized : Vector3.zero;
        }

        private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}
