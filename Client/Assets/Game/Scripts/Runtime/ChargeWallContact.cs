using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 돌진으로 몸이 벽에 부딪힌 자리(#170)를 막힘 판정의 캐스트 hit에서 정한다. 표시에만 쓰고 규칙에는 쓰지 않는다.
    /// 캡슐 캐스트는 평평한 벽과 몸의 옆면이 선으로 닿아 닿은 점의 높이가 일정하지 않다(발 근처일 수도 있다).
    /// 그래서 정한 높이(발에서 몸 캡슐 높이 × heightRatio: 머리·뿔 높이)에서 면 쪽으로(법선 반대 방향) 같은 콜라이더에 선을 쏴,
    /// 같은 면(법선이 거의 같음)에 닿으면 그 점을 쓴다. 캡슐 높이는 그 순간의 값이라 유닛마다 키가 달라도, 앉아 있어도 캡슐 안 높이다.
    /// 그 높이에 그 면이 없으면(낮은 담, 모서리, 굽은 면) 캐스트가 닿은 점과 법선을 그대로 쓴다.
    /// </summary>
    internal static class ChargeWallContact
    {
        // 몸에서 면까지 살피는 거리에 더하는 여유, m. 캐스트 거리(이동 전)와 접촉 여유를 넉넉히 덮는다.
        private const float ProbeExtra = 0.3f;

        // 같은 면으로 보는 법선의 내적 하한(약 18도).
        private const float SameFaceDot = 0.95f;

        /// <param name="hit">막힘 판정의 캐스트가 벽에 닿은 hit(collider가 있어야 한다).</param>
        /// <param name="body">부딪힌 몸. null이면 hit을 그대로 쓴다.</param>
        /// <param name="heightRatio">지점의 높이: 발에서 몸 캡슐 높이의 몇 배인지, 0(발)~1(머리 꼭대기).</param>
        /// <param name="point">부딪힌 지점(월드, 벽 면 위).</param>
        /// <param name="normal">면 법선(벽에서 바깥쪽, 길이 1).</param>
        public static void Resolve(RaycastHit hit, CharacterController body, float heightRatio, out Vector3 point,
            out Vector3 normal)
        {
            point = hit.point;
            normal = hit.normal.normalized;
            if (body == null || hit.collider == null)
            {
                return;
            }

            var bodyTransform = body.transform;
            var scale = bodyTransform.lossyScale;
            var radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var height = Mathf.Max(body.height * Mathf.Abs(scale.y), radius * 2f);
            var feet = bodyTransform.TransformPoint(body.center).y - height * 0.5f;
            var y = feet + height * Mathf.Clamp01(heightRatio);

            // 캐스트가 닿은 점을 지나는 세로선 위, 정한 높이에서 면 쪽으로 쏜다(면을 따라 옆으로 밀리지 않게).
            var origin = new Vector3(hit.point.x, y, hit.point.z) + normal * (radius + ProbeExtra);
            if (hit.collider.Raycast(new Ray(origin, -normal), out var face, radius + ProbeExtra * 2f)
                && Vector3.Dot(face.normal, normal) >= SameFaceDot)
            {
                point = face.point;
                normal = face.normal.normalized;
            }
        }
    }
}
