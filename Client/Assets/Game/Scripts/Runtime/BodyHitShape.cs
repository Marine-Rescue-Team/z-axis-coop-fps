using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 사격이 유닛의 몸을 맞히는 모양: CharacterController에 선언된 캡슐(center, height, radius)을 쏘는 순간의 transform으로 계산한 것(#237).
    /// PhysX가 CharacterController 아래에 만드는 물리 모양은 선언된 캡슐을 중심 기준 약 0.8배로 줄인 것이라(반지름·위아래 모두),
    /// 물리 레이캐스트로는 보이는 몸의 위쪽과 옆 가장자리가 맞지 않는다. 그래서 사격의 몸 판정만 이 계산으로 한다.
    /// 이동 충돌은 그대로 물리 모양을 쓰고, 이 계산은 물리에 아무 영향이 없다. 쏘는 순간의 transform을 쓰므로
    /// 같은 프레임에 움직인 유닛도 지금 자리로 판정한다(HeadHitbox와 같은 이유, #99).
    /// 크기 배율: 반지름은 x·z 배율 가운데 큰 쪽, 높이는 y 배율을 곱한다(CharacterController와 같다). 캡슐 축은 늘 세계 위쪽이다.
    /// 높이가 지름보다 작으면 구로 본다.
    /// </summary>
    internal static class BodyHitShape
    {
        /// <summary>controller의 선언된 캡슐(세계 좌표): 아래·위 반구의 중심과 반지름.</summary>
        public static void GetCapsule(CharacterController controller, out Vector3 bottom, out Vector3 top,
            out float radius)
        {
            var transform = controller.transform;
            var scale = transform.lossyScale;
            radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var halfHeight = controller.height * Mathf.Abs(scale.y) * 0.5f;
            var segmentHalf = Mathf.Max(0f, halfHeight - radius);
            var center = transform.TransformPoint(controller.center);
            bottom = center - Vector3.up * segmentHalf;
            top = center + Vector3.up * segmentHalf;
        }

        /// <summary>선언된 캡슐을 감싸는 상자의 대각선 길이, m. 맞은 몸 뒤로 머리를 찾을 거리에 쓴다.</summary>
        public static float Extent(CharacterController controller)
        {
            GetCapsule(controller, out var bottom, out var top, out var radius);
            var diameter = radius * 2f;
            var height = top.y - bottom.y + diameter;
            return Mathf.Sqrt(diameter * diameter * 2f + height * height);
        }

        /// <summary>
        /// ray가 원점에서 maxDistance 안에서 controller의 선언된 캡슐에 처음 들어가는 거리와 그 자리의 바깥 법선.
        /// 원점이 캡슐 안이면 거리 0, 법선은 레이 반대 방향이다(붙어서 쏠 때). 지나지 않으면 false.
        /// </summary>
        public static bool Raycast(CharacterController controller, Ray ray, float maxDistance, out float distance,
            out Vector3 normal)
        {
            GetCapsule(controller, out var bottom, out var top, out var radius);
            return Raycast(bottom, top, radius, ray, maxDistance, out distance, out normal);
        }

        /// <summary>세로 캡슐(아래 반구 중심 bottom, 위 반구 중심 top, bottom.xz == top.xz, 반지름 radius)에 대한 Raycast.</summary>
        internal static bool Raycast(Vector3 bottom, Vector3 top, float radius, Ray ray, float maxDistance,
            out float distance, out Vector3 normal)
        {
            distance = 0f;
            normal = Vector3.zero;
            if (!(radius > 0f) || !(maxDistance >= 0f))
            {
                return false;
            }

            var origin = ray.origin;
            var direction = ray.direction.normalized;
            var radiusSqr = radius * radius;

            // 원점이 캡슐 안이면 바로 맞는다.
            var nearestOnAxis = new Vector3(bottom.x, Mathf.Clamp(origin.y, bottom.y, top.y), bottom.z);
            if ((origin - nearestOnAxis).sqrMagnitude <= radiusSqr)
            {
                normal = -direction;
                return true;
            }

            var best = float.PositiveInfinity;
            var bestNormal = Vector3.zero;

            // 옆면(원기둥): 수평 성분만으로 원과 만나는 곳 가운데 들어가는 쪽. 그 높이가 두 반구 중심 사이일 때만 옆면이다.
            var offsetX = origin.x - bottom.x;
            var offsetZ = origin.z - bottom.z;
            var a = direction.x * direction.x + direction.z * direction.z;
            if (a > 1e-12f)
            {
                var b = offsetX * direction.x + offsetZ * direction.z;
                var c = offsetX * offsetX + offsetZ * offsetZ - radiusSqr;
                var discriminant = b * b - a * c;
                if (discriminant >= 0f)
                {
                    var t = (-b - Mathf.Sqrt(discriminant)) / a;
                    var y = origin.y + direction.y * t;
                    if (t >= 0f && y >= bottom.y && y <= top.y)
                    {
                        best = t;
                        bestNormal = new Vector3(offsetX + direction.x * t, 0f, offsetZ + direction.z * t) / radius;
                    }
                }
            }

            // 위·아래 반구. 들어가는 점이 그 반구 쪽(위 반구면 top 위, 아래 반구면 bottom 아래)에 있을 때만 겉면이다.
            TrySphere(top, true);
            TrySphere(bottom, false);

            if (best > maxDistance)
            {
                return false;
            }

            distance = best;
            normal = bestNormal;
            return true;

            void TrySphere(Vector3 center, bool upper)
            {
                var toOrigin = origin - center;
                var b = Vector3.Dot(toOrigin, direction);
                var c = toOrigin.sqrMagnitude - radiusSqr;
                var discriminant = b * b - c;
                if (discriminant < 0f)
                {
                    return;
                }

                var t = -b - Mathf.Sqrt(discriminant);
                if (t < 0f || t >= best)
                {
                    return;
                }

                var point = origin + direction * t;
                if (upper ? point.y < top.y : point.y > bottom.y)
                {
                    return;
                }

                best = t;
                bestNormal = (point - center) / radius;
            }
        }
    }
}
