using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 돌진이 벽에 정면으로 막혔는지 정하는 계산(임시 규칙, 기획서에 없음. 상자에 닿으면 멈추는 규칙에 맞췄다).
    /// 바깥 계층이 이동 중 부딪힌 면의 법선을 넘기면, 벽(가파른 면)이고 그 면이 돌진 방향과 maxAngle 안으로 마주 보면 true.
    /// 바닥·걸어 오를 수 있는 경사·천장(법선의 Y 절댓값이 WallNormalMaxY 이상)은 벽이 아니다.
    /// 벽을 비스듬히 스치는 경우(면과 돌진 방향이 maxAngle보다 크게 벌어짐)는 막힌 것이 아니다.
    /// 올라설 수 있는 턱(계단)은 법선만으로 가릴 수 없으므로 바깥 계층이 넘기기 전에 뺀다.
    /// </summary>
    public static class ChargeWallRule
    {
        /// <summary>법선의 Y 절댓값이 이보다 작아야 벽이다(약 45도보다 가파른 면). UnitMotorDriver의 벽 기준과 같은 값이다.</summary>
        public const float WallNormalMaxY = 0.7f;

        /// <param name="direction">돌진 방향. Y는 버린다.</param>
        /// <param name="normal">부딪힌 면의 법선(면에서 엠버 쪽). 길이는 상관없다.</param>
        /// <param name="maxAngleDegrees">돌진 방향과 면이 마주 보는 각도(돌진 방향과 법선 반대 방향 사이)가 이 이하이면 막혔다.</param>
        public static bool IsBlockedHeadOn(Vector3 direction, Vector3 normal, float maxAngleDegrees)
        {
            var length = normal.Length();
            if (!(length > 1e-6f) || float.IsInfinity(length)
                || !(Math.Abs(normal.Y / length) < WallNormalMaxY))
            {
                return false;
            }

            var flatDirection = new Vector2(direction.X, direction.Z);
            var flatNormal = new Vector2(normal.X, normal.Z);
            var directionLength = flatDirection.Length();
            var normalLength = flatNormal.Length();
            if (!(directionLength > 1e-6f) || !(normalLength > 1e-6f))
            {
                return false;
            }

            // 마주 보는 정도: 1이면 정면, 0이면 벽과 나란히, 음수면 벽에서 멀어지는 방향.
            var facing = -Vector2.Dot(flatDirection, flatNormal) / (directionLength * normalLength);
            var limit = Math.Cos(maxAngleDegrees * Math.PI / 180.0);

            // 각도가 딱 maxAngle이면 막힌 것으로 본다. 계산 오차로 빠지지 않게 조금 여유를 둔다.
            return facing > 0f && facing >= limit - 1e-6;
        }
    }
}
