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
        /// 바닥에 닿은 점(키다리의 발, 폭발 지점)에서 검사할 때 위로 띄우는 높이, m.
        /// 그 점에서 바로 쏘면 밟고 있는 바닥 면에 곧장 막힐 수 있어서 띄운다.
        /// </summary>
        internal const float GroundLift = 0.25f;

        private static RaycastHit[] hits = new RaycastHit[16];

        /// <summary>
        /// from에서 to까지의 선분에 벽이 하나도 없으면 true. 트리거는 보지 않는다.
        /// 두 점이 같으면 true, 좌표가 유한하지 않으면 false. 시작점을 품은 콜라이더는 물리 질의가 찾지 않으므로 막지 않는다.
        /// </summary>
        public static bool IsClear(Vector3 from, Vector3 to, int layerMask)
        {
            if (!IsFinite(from) || !IsFinite(to))
            {
                return false;
            }

            var offset = to - from;
            var distance = offset.magnitude;
            if (!(distance > 0f))
            {
                return true;
            }

            // 유한한 좌표끼리도 차이가 너무 크면 길이가 넘친다.
            if (float.IsInfinity(distance))
            {
                return false;
            }

            var direction = offset / distance;
            while (true)
            {
                var count = Physics.RaycastNonAlloc(from, direction, hits, distance, layerMask,
                    QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    if (IsWall(hits[i].collider))
                    {
                        return false;
                    }
                }

                // 버퍼가 덜 찼으면 선분 위의 콜라이더를 모두 본 것이다.
                // 꽉 찼으면 결과에 빠진 벽이 있을 수 있다. 가려지지 않았다고 단정하지도, 가려졌다고 보지도 않고
                // 버퍼를 두 배로 넓혀 다시 본다. 선분 위의 콜라이더 수는 유한하므로 반드시 끝난다(넓힌 버퍼는 다음 검사에서 다시 쓴다).
                if (count < hits.Length)
                {
                    return true;
                }

                Array.Resize(ref hits, hits.Length * 2);
            }
        }

        /// <summary>이 규칙의 벽인지. null이거나 트리거이거나 부모 쪽에 피해 대상이 있으면 false.</summary>
        public static bool IsWall(Collider collider)
        {
            return collider != null && !collider.isTrigger && collider.GetComponentInParent<IDamageableSource>() == null;
        }

        /// <summary>
        /// 유닛의 몸 중심. 유닛에 연결된 오브젝트의 CharacterController 중심이고, 연결된 오브젝트나 컨트롤러가 없으면 유닛 위치다.
        /// </summary>
        internal static Vector3 BodyCenter(Unit unit)
        {
            if (UnitLink.TryFind(unit, out var link) && link.TryGetComponent<CharacterController>(out var controller))
            {
                return link.transform.TransformPoint(controller.center);
            }

            return unit.Position.ToUnity();
        }

        private static bool IsFinite(Vector3 position) => IsFinite(position.x) && IsFinite(position.y)
            && IsFinite(position.z);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
