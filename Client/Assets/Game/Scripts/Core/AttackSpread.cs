using System;

namespace Game.Core
{
    /// <summary>
    /// 연사할수록 벌어지는 탄 퍼짐의 수치. 만든 뒤에는 바뀌지 않는다. 진행 상태는 Attack이 가진다.
    /// 퍼짐은 조준선에서 벗어날 수 있는 최대 각도(원뿔의 반각), 도.
    /// 한 발을 쏠 때 그 발은 쏘기 전의 퍼짐을 쓰고, 쏜 뒤에 PerShot만큼 커진다(Max에서 멈춘다). 그래서 첫 발은 늘 0도다.
    /// 마지막 발에서 RecoveryDelay초가 지나면 초당 RecoveryRate도씩 0까지 줄어든다.
    /// </summary>
    public sealed class AttackSpread
    {
        /// <summary>한 발마다 커지는 각도, 도. 0 초과.</summary>
        public float PerShot { get; }

        /// <summary>최대 각도, 도. 0 초과 90 미만.</summary>
        public float Max { get; }

        /// <summary>마지막 발 뒤 회복을 시작하기까지의 시간, 초. 0 이상.</summary>
        public float RecoveryDelay { get; }

        /// <summary>회복 속도, 도/초. 0 초과.</summary>
        public float RecoveryRate { get; }

        public AttackSpread(float perShot, float max, float recoveryDelay, float recoveryRate)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(perShot > 0f) || float.IsInfinity(perShot))
            {
                throw new ArgumentOutOfRangeException(nameof(perShot));
            }

            if (!(max > 0f && max < 90f))
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }

            if (!(recoveryDelay >= 0f) || float.IsInfinity(recoveryDelay))
            {
                throw new ArgumentOutOfRangeException(nameof(recoveryDelay));
            }

            // 회복하지 않으면 한 번 벌어진 퍼짐이 판 끝까지 남으므로 받지 않는다.
            if (!(recoveryRate > 0f) || float.IsInfinity(recoveryRate))
            {
                throw new ArgumentOutOfRangeException(nameof(recoveryRate));
            }

            PerShot = perShot;
            Max = max;
            RecoveryDelay = recoveryDelay;
            RecoveryRate = recoveryRate;
        }
    }
}
