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
        private int nextCorner = 1;
        private NavMeshPath path;
        private bool hasRequested;
        private float repathRemaining;
        private Vector3 requestedDestination;
        private bool pathPartial;
        private bool startOnNavMesh;

        /// <summary>지금 따라가는 NavMesh 길이 있는지. 없으면 Steer는 곧장 목적지로 향한다.</summary>
        public bool HasPath => cornerCount >= 2;

        /// <summary>지금 길에서 다음에 향할 모퉁이의 번호. 길을 새로 구하면 1이고, 모퉁이를 지날 때만 커진다.</summary>
        public int NextCornerIndex => nextCorner;

        /// <summary>
        /// 마지막 Steer 기준으로 목적지 쪽에 더 갈 길이 없는지. 출발점은 NavMesh 위인데, 목적지 근처에 NavMesh가 없거나
        /// 길이 없거나(PathInvalid), 끝까지 못 가는 길(PathPartial)의 마지막 모퉁이까지 왔으면 true. 이때 Steer는 목적지로 곧장 향하므로
        /// 그 방향이 벽을 향할 수 있다. 출발점이 NavMesh 밖이거나 NavMesh가 아예 없으면 false다(곧장 가서 NavMesh로 돌아가게 둔다).
        /// 다음 재계산(간격, 목적지 이동, ResetPath)에서 길이 생기면 false로 돌아간다. Steer를 부르기 전이나 ResetPath 뒤에는 false.
        /// </summary>
        public bool IsDestinationUnreachable { get; private set; }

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

                // 처음 구한 뒤의 첫 재계산만 인스턴스마다 다르게 당긴다. 같은 프레임에 나온 적들이
                // 매번 같은 프레임에 길을 다시 구하지 않게 한다.
                var firstRequest = !hasRequested;
                cornerCount = CalculatePath(position, destination, navMeshSampleDistance, path, corners);
                pathPartial = cornerCount > 0 && path.status == NavMeshPathStatus.PathPartial;
                // 출발점이 NavMesh 밖이거나 NavMesh가 아예 없으면 목적지 쪽 사정을 알 수 없다. 그때는 예전처럼 곧장 가게 둔다.
                startOnNavMesh = cornerCount > 0
                                 || NavMesh.SamplePosition(position, out _, navMeshSampleDistance, NavMesh.AllAreas);
                nextCorner = 1;
                hasRequested = true;
                requestedDestination = destination;
                repathRemaining = firstRequest ? FirstRepathDelay() : repathInterval;
            }

            if (TryPickNextCorner(corners, cornerCount, position, cornerReachDistance, ref nextCorner,
                    out var corner))
            {
                IsDestinationUnreachable = false;
                return HorizontalDirection(position, corner);
            }

            IsDestinationUnreachable = startOnNavMesh && (cornerCount == 0 || pathPartial);
            return HorizontalDirection(position, destination);
        }

        /// <summary>따라가던 길을 버린다. 다음 Steer에서 바로 다시 구한다. 풀에서 꺼낼 때 부른다.</summary>
        public void ResetPath()
        {
            IsDestinationUnreachable = false;
            pathPartial = false;
            startOnNavMesh = false;
            cornerCount = 0;
            nextCorner = 1;
            hasRequested = false;
            repathRemaining = 0f;
            if (path != null)
            {
                path.ClearCorners();
            }
        }

        /// <summary>
        /// 처음 길을 구한 뒤 첫 재계산까지의 시간, 초. (0, repathInterval] 안에서 인스턴스마다 다르다.
        /// 난수 대신 인스턴스 ID로 정한다. 황금비의 소수부를 곱해 이어진 ID도 고르게 흩어지게 한다.
        /// </summary>
        private float FirstRepathDelay()
        {
            var fraction = (float)(unchecked((uint)GetInstanceID()) * 0.6180339887498949 % 1.0);
            return repathInterval * (1f - fraction);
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
        /// nextIndex(같은 길에서 지난번에 고른 번호, 새 길이면 1)부터 보며, position에서 수평 거리가 reachDistance 안인
        /// 모퉁이는 지난 것으로 보고 건너뛴다. 반경 밖이어도 이미 지나친 모퉁이(마지막 모퉁이 제외, <see cref="HasPassedCorner"/>)는
        /// 건너뛴다. 처음으로 남은 모퉁이를 고르고 nextIndex를 그 번호로 옮긴다.
        /// nextIndex는 커지기만 한다. 그래서 지나친 모퉁이로 되돌아가지 않는다(corners[0]은 출발점이라 늘 건너뛴다).
        /// 남은 모퉁이가 모두 가까우면(길 끝에 다 왔으면) nextIndex를 끝으로 옮기고 false.
        /// </summary>
        public static bool TryPickNextCorner(IReadOnlyList<Vector3> corners, int count, Vector3 position,
            float reachDistance, ref int nextIndex, out Vector3 corner)
        {
            corner = default;
            if (corners == null)
            {
                return false;
            }

            var limit = Math.Min(count, corners.Count);
            var reachSqr = reachDistance * reachDistance;
            var i = Math.Max(1, nextIndex);
            for (; i < limit; i++)
            {
                if (HorizontalSqrDistance(corners[i], position) <= reachSqr)
                {
                    continue;
                }

                // 조향으로 옆으로 돌다 도달 반경을 밟지 못하고 지나친 모퉁이는 지난 것으로 본다(마지막 모퉁이는 제외).
                if (i + 1 < limit
                    && HasPassedCorner(corners[i - 1], corners[i], corners[i + 1], position, reachDistance))
                {
                    continue;
                }

                nextIndex = i;
                corner = corners[i];
                return true;
            }

            nextIndex = Math.Max(nextIndex, i);
            return false;
        }

        /// <summary>
        /// 모퉁이를 이미 지나쳤는지(수평). 둘 중 하나면 지나친 것이다.
        /// <list type="bullet">
        /// <item>모퉁이에서 position으로의 변위가 들어오는 선분(previous → corner) 방향으로도,
        /// 나가는 선분(corner → following) 방향으로도 앞쪽(내적 &gt; 0)이다.</item>
        /// <item>나가는 선분 위로 이미 나아갔다: 나가는 방향으로 앞쪽이고, 나가는 선분이 놓인 직선까지의 수직 거리가
        /// reachDistance 이하이며, 들어오는 방향으로 모퉁이보다 reachDistance 넘게 앞(모퉁이 전)에 있지 않다.
        /// 직각 모퉁이를 돌아 나가는 선분 위에 선 경우(들어오는 방향 내적이 0이거나 아주 작은 음수)를 잡는다.</item>
        /// </list>
        /// 나가는 방향만 보면 아직 모퉁이에 닿기 전인 안쪽 위치(나가는 직선에서 멀다)나, 되돌아 꺾는 길에서 들어오는 선분 위
        /// (나가는 직선에 가까워도 모퉁이보다 한참 전이다)를 지난 것으로 잘못 보므로 위 조건을 함께 본다.
        /// 선분 길이가 0이면 지나치지 않은 것으로 본다.
        /// </summary>
        private static bool HasPassedCorner(Vector3 previous, Vector3 corner, Vector3 following, Vector3 position,
            float reachDistance)
        {
            var offsetX = position.x - corner.x;
            var offsetZ = position.z - corner.z;
            var incomingX = corner.x - previous.x;
            var incomingZ = corner.z - previous.z;
            var outgoingX = following.x - corner.x;
            var outgoingZ = following.z - corner.z;
            var pastIncoming = offsetX * incomingX + offsetZ * incomingZ;
            var pastOutgoing = offsetX * outgoingX + offsetZ * outgoingZ;
            if (!(pastOutgoing > 0f))
            {
                return false;
            }

            if (pastIncoming > 0f)
            {
                return true;
            }

            var incomingLength = Mathf.Sqrt(incomingX * incomingX + incomingZ * incomingZ);
            var outgoingLength = Mathf.Sqrt(outgoingX * outgoingX + outgoingZ * outgoingZ);
            if (!(incomingLength > 0f) || !(outgoingLength > 0f) || !(reachDistance >= 0f))
            {
                return false;
            }

            // 들어오는 방향으로 모퉁이까지 남은 거리와 나가는 직선까지의 수직 거리.
            var beforeCorner = -pastIncoming / incomingLength;
            var offLine = Mathf.Abs(offsetX * outgoingZ - offsetZ * outgoingX) / outgoingLength;
            return beforeCorner <= reachDistance && offLine <= reachDistance;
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
