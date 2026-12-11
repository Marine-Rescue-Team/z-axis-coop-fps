using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 뿔 들이받기가 닿은 적을 미는 방향(#127, 클라 제안. 기획 결정 대기).
    /// 항상 돌진 방향을 주로 하고, 적이 돌진 경로의 중심선에서 치우친 만큼 옆 성분을 더한다.
    /// 중심선은 돌진 시작점(돌진을 시작할 때 엠버의 위치)에서 돌진 방향으로 뻗은 선이다. 엠버의 지금 위치는 쓰지 않는다
    /// (뭉친 적이 엠버를 중심으로 퍼지지 않게).
    /// 치우침 t = clamp((적 위치 − 시작점)·오른쪽 / 판정 반경, −1, 1). 오른쪽은 돌진 방향의 수평 오른쪽이다.
    /// 방향 = 정규화(앞 × cos(최대 각도) + 오른쪽 × t × sin(최대 각도)). 그래서 중심선 위면 돌진 방향 그대로,
    /// 판정 반경만큼(이상) 치우치면 정확히 최대 각도의 대각선이다. 최대 각도가 90도면 옆으로만 민다.
    /// </summary>
    public static class ChargePushRule
    {
        /// <param name="chargeStart">돌진 시작점. Y는 버린다.</param>
        /// <param name="chargeDirection">돌진 방향. Y는 버리고 길이 1로 맞춘다. 수평 길이가 0이면 +Z로 본다.</param>
        /// <param name="targetPosition">닿은 적의 위치. Y는 버린다.</param>
        /// <param name="hitRadius">판정 반경, m. 0 이하이면 치우침을 0으로 본다.</param>
        /// <param name="maxAngleDegrees">최대 각도, 도. 0~90으로 자른다. NaN이면 0.</param>
        /// <returns>길이 1인 수평 방향.</returns>
        public static Vector3 Direction(Vector3 chargeStart, Vector3 chargeDirection, Vector3 targetPosition,
            float hitRadius, float maxAngleDegrees)
        {
            var forward = new Vector3(chargeDirection.X, 0f, chargeDirection.Z);
            var forwardLength = forward.Length();
            forward = forwardLength > 1e-6f && !float.IsInfinity(forwardLength) ? forward / forwardLength : Vector3.UnitZ;

            // 위가 +Y인 왼손 좌표계(Unity)에서 앞의 오른쪽. 앞이 +Z면 +X다.
            var right = new Vector3(forward.Z, 0f, -forward.X);
            var offset = targetPosition - chargeStart;
            var side = offset.X * right.X + offset.Z * right.Z;
            var t = hitRadius > 0f ? side / hitRadius : 0f;
            t = float.IsNaN(t) ? 0f : Math.Clamp(t, -1f, 1f);

            var angle = float.IsNaN(maxAngleDegrees) ? 0f : Math.Clamp(maxAngleDegrees, 0f, 90f);
            var radians = angle * Math.PI / 180.0;
            var direction = forward * (float)Math.Cos(radians) + right * (t * (float)Math.Sin(radians));
            var length = direction.Length();

            // 최대 각도가 90도이고 중심선 위면 길이가 0이 된다. 그때는 돌진 방향으로 민다.
            return length > 1e-6f ? direction / length : forward;
        }

        /// <summary>
        /// 끝 밀림의 세기(#159). 돌진에 오래 끌려온 적일수록 약하게 밀린다: 비율 r = 끌려간 시간 ÷ 돌진 지속 시간(0~1로 자름),
        /// 세기 = 1 + (minScale − 1) × r. 막바지에 닿은 적(r = 0)은 1, 처음부터 끝까지 끌려온 적(r = 1)은 minScale이다.
        /// 엄밀한 반비례(1/x)는 0 근처에서 발산하므로 선형으로 줄인다. minScale은 0과 1 사이로 자른다(1이면 늘 1).
        /// 지속 시간이 0 이하이거나 값이 숫자가 아니면 1(줄이지 않는다).
        /// </summary>
        /// <param name="carriedTime">그 적이 붙잡힌 순간부터 돌진이 끝날 때까지의 시간, 초.</param>
        /// <param name="chargeDuration">돌진의 지속 시간(설정 값), 초. 돌진이 일찍 끝나도 이 값으로 나눈다.</param>
        /// <param name="minScale">처음부터 끝까지 끌려온 적의 세기(EmberKitDefinition.PushMinScale).</param>
        public static float Scale(float carriedTime, float chargeDuration, float minScale)
        {
            if (!(chargeDuration > 0f) || float.IsNaN(carriedTime) || float.IsNaN(minScale))
            {
                return 1f;
            }

            var r = Math.Clamp(carriedTime / chargeDuration, 0f, 1f);
            return 1f + (Math.Clamp(minScale, 0f, 1f) - 1f) * r;
        }
    }
}
