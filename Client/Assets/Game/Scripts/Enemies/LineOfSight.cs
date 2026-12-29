using System;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 적의 시야 검사. 키다리가 던질지 정할 때와 투척물이 폭발할 때 같은 규칙을 쓴다.
    /// 벽: 트리거가 아닌 콜라이더 가운데 부모 쪽에 피해 대상(IDamageableSource: 유닛, 거점, 파괴 가능한 상자)이 없는 것.
    /// 그래서 유닛·거점·상자는 시야를 가리지 않고 맵 지형만 가린다. 쓰러진 적과 부서진 상자는 콜라이더가 꺼져 있어 자연히 빠진다.
    /// 메인 스레드에서만 부른다(버퍼를 함께 쓴다).
    /// </summary>
    public static class LineOfSight
    {
        /// <summary>
        /// 시야 검사가 보는 레이어. 기존 레이캐스트(UnitMotorDriver, ChargeSweep)와 같이 Ignore Raycast 레이어는 보지 않는다.
        /// </summary>
        public const int Layers = Physics.DefaultRaycastLayers;

        /// <summary>
        /// 바닥에 닿은 점(키다리의 발, 폭발 지점, 컨트롤러 없는 유닛의 발)에서 검사할 때 위로 띄우는 높이, m.
        /// 그 점에서 바로 쏘면 밟고 있는 바닥 면에 곧장 막힐 수 있어서 띄운다.
        /// </summary>
        internal const float GroundLift = 0.25f;

        /// <summary>시야 원점을 올리다 벽에 막히면 막힌 점에서 이만큼 아래에 둔다, m.</summary>
        internal const float LiftMargin = 0.02f;

        internal const int InitialBufferSize = 16;

        // 짧은 거리만 보므로 이만큼이면 넉넉하다.
        private static readonly RaycastHit[] coverHits = new RaycastHit[32];

        private static RaycastHit[] hits = new RaycastHit[InitialBufferSize];

        /// <summary>지금 버퍼 길이(테스트용).</summary>
        internal static int BufferLength => hits.Length;

        /// <summary>버퍼를 처음 크기로 되돌린다(테스트용).</summary>
        internal static void ResetBuffer()
        {
            hits = new RaycastHit[InitialBufferSize];
        }

        /// <summary>
        /// from에서 to까지의 선분에 벽이 하나도 없으면 true. 트리거는 보지 않는다.
        /// 두 점이 같으면 true, 좌표가 유한하지 않으면 false. 시작점을 품은 콜라이더는 물리 질의가 찾지 않으므로 막지 않는다.
        /// 그래서 원점이 벽 안에 들어가지 않게 하려면 ClearPointToward로 원점을 정한다.
        /// </summary>
        public static bool IsClear(Vector3 from, Vector3 to, int layerMask)
        {
            if (!TryGetRay(from, to, out var direction, out var distance))
            {
                return false;
            }

            return !(distance > 0f) || !FindWall(from, direction, distance, layerMask, false, out _);
        }

        /// <summary>
        /// from에서 to 쪽으로 가다 처음 만나는 벽 바로 앞(LiftMargin 아래)까지의 점. 벽이 없으면 to.
        /// 좌표가 유한하지 않으면 from. 밟고 있는 바닥에서 위로 올릴 때 그 바닥은 레이가 멀어지는 면이라 맞지 않는다.
        /// 바닥 위의 점을 띄워 시야 원점으로 쓸 때, 띄운 점이 위의 층판이나 벽 안에 들어가 그 벽을 못 보는 일을 막는다.
        /// </summary>
        public static Vector3 ClearPointToward(Vector3 from, Vector3 to, int layerMask)
        {
            if (!TryGetRay(from, to, out var direction, out var distance) || !(distance > 0f))
            {
                return from;
            }

            if (!FindWall(from, direction, distance, layerMask, true, out var wallDistance))
            {
                return to;
            }

            return from + direction * Mathf.Max(0f, wallDistance - LiftMargin);
        }

        /// <summary>
        /// 두 점 사이에 거점이나 부서지지 않은 상자가 있는지. 시야는 막지 않지만 날아가는 것은 막는 물체다.
        /// 굵은 판정(SphereCast)이 상자 바로 뒤의 플레이어에게 먼저 닿는 것을 거르는 데 쓴다.
        /// </summary>
        internal static bool IsCovered(Vector3 from, Vector3 to)
        {
            var path = to - from;
            var count = Physics.RaycastNonAlloc(from, path.normalized, coverHits, path.magnitude, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            var covered = false;
            for (var index = 0; index < count; index++)
            {
                covered |= UnitLink.TryGetDamageable(coverHits[index].collider, out var damageable) && !(damageable is Unit)
                           && !(damageable is Destructible crate && crate.IsBroken);
            }

            Array.Clear(coverHits, 0, count);
            return covered;
        }

        /// <summary>
        /// 이 규칙의 벽인지. null이거나 트리거이거나 부모 쪽에 피해 대상이 있으면 false.
        /// 지형 장치(컨베이어 패널 등)는 피해 대상이지만 부서져 사라지지 않고 적의 공격에 반응하지도 않으므로 벽으로 본다.
        /// </summary>
        public static bool IsWall(Collider collider)
        {
            if (collider == null || collider.isTrigger)
            {
                return false;
            }

            var source = collider.GetComponentInParent<IDamageableSource>();
            return source == null || source is ITerrainDevice;
        }

        /// <summary>
        /// 유닛의 몸 중심. 유닛에 연결된 오브젝트의 CharacterController 중심이다.
        /// 연결된 오브젝트나 컨트롤러가 없으면 유닛 위치(발)에서 GroundLift만큼 띄운 점이다. 발에 그대로 대면 바닥 면에 걸리기 때문이다.
        /// </summary>
        internal static Vector3 BodyCenter(Unit unit)
        {
            if (UnitLink.TryFind(unit, out var link) && link.TryGetComponent<CharacterController>(out var controller))
            {
                return link.transform.TransformPoint(controller.center);
            }

            return unit.Position.ToUnity() + Vector3.up * GroundLift;
        }

        private static bool TryGetRay(Vector3 from, Vector3 to, out Vector3 direction, out float distance)
        {
            direction = default;
            distance = 0f;
            if (!IsFinite(from) || !IsFinite(to))
            {
                return false;
            }

            var offset = to - from;
            distance = offset.magnitude;
            // 유한한 좌표끼리도 차이가 너무 크면 길이가 넘친다.
            if (float.IsInfinity(distance))
            {
                return false;
            }

            if (distance > 0f)
            {
                direction = offset / distance;
            }

            return true;
        }

        /// <summary>
        /// 구간 안의 벽을 찾는다. nearest면 가장 가까운 벽의 거리를, 아니면 처음 찾은 벽의 거리를 wallDistance에 담는다.
        /// </summary>
        private static bool FindWall(Vector3 from, Vector3 direction, float distance, int layerMask, bool nearest,
            out float wallDistance)
        {
            wallDistance = float.PositiveInfinity;
            while (true)
            {
                var count = Physics.RaycastNonAlloc(from, direction, hits, distance, layerMask,
                    QueryTriggerInteraction.Ignore);
                var found = false;
                for (var i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if (!IsWall(hit.collider))
                    {
                        continue;
                    }

                    if (!nearest)
                    {
                        wallDistance = hit.distance;
                        return true;
                    }

                    found = true;
                    wallDistance = Mathf.Min(wallDistance, hit.distance);
                }

                // 버퍼가 덜 찼으면 구간 위의 콜라이더를 모두 본 것이다.
                // 꽉 찼으면 결과에 빠진 벽(가장 가까운 벽 포함)이 있을 수 있다. 가려지지 않았다고 단정하지도, 가려졌다고 보지도 않고
                // 버퍼를 두 배로 넓혀 다시 본다. 구간 위의 콜라이더 수는 유한하므로 반드시 끝난다(넓힌 버퍼는 다음 검사에서 다시 쓴다).
                if (count < hits.Length)
                {
                    return found;
                }

                Array.Resize(ref hits, hits.Length * 2);
            }
        }

        private static bool IsFinite(Vector3 position) => IsFinite(position.x) && IsFinite(position.y)
            && IsFinite(position.z);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
