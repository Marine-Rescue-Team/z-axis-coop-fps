using System;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 궁극기 게이지와 스킬 수치. 만든 뒤에는 바뀌지 않는다.
    /// 스킬 1(뿔 들이받기)은 이동(#24)이 들어온 뒤에 더한다.
    /// </summary>
    public sealed class EmberKitDefinition
    {
        /// <summary>궁극기 게이지 최대치. 1 이상.</summary>
        public int UltimateMax { get; }

        /// <summary>공용 간격, 초. 어느 스킬이든 쓰면 이 시간 동안 다른 스킬도 못 쓴다. 0이면 없다.</summary>
        public float SharedGap { get; }

        /// <summary>붉은 코 폭주(궁극기)의 재사용 대기와 지속 시간.</summary>
        public AbilityDefinition Frenzy { get; }

        /// <summary>폭주 중 피해 배율. 0 초과.</summary>
        public float FrenzyDamageMultiplier { get; }

        /// <summary>폭주 중 연사 배율. 0 초과.</summary>
        public float FrenzyFireRateMultiplier { get; }

        /// <summary>true이면 폭주 중에도 게이지가 찬다. false이면 폭주가 끝날 때까지 차지 않는다.</summary>
        public bool FrenzyChargesGauge { get; }

        /// <summary>방울 호령(스킬 2)의 재사용 대기와 지속 시간.</summary>
        public AbilityDefinition HornCall { get; }

        /// <summary>방울 호령 중 아군 이동 속도 배율. 0 초과.</summary>
        public float HornCallMoveSpeedMultiplier { get; }

        /// <summary>방울 호령 중 아군 재장전 속도 배율. 0 초과.</summary>
        public float HornCallReloadSpeedMultiplier { get; }

        /// <summary>방울 호령 반경, m. 쓰는 순간 엠버에서 이 거리 안의 아군(엠버 포함)이 대상이다. 0 이상.</summary>
        public float HornCallRadius { get; }

        public EmberKitDefinition(int ultimateMax, float sharedGap,
            AbilityDefinition frenzy, float frenzyDamageMultiplier, float frenzyFireRateMultiplier,
            bool frenzyChargesGauge,
            AbilityDefinition hornCall, float hornCallMoveSpeedMultiplier, float hornCallReloadSpeedMultiplier,
            float hornCallRadius)
        {
            if (ultimateMax < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(ultimateMax));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(sharedGap >= 0f) || float.IsInfinity(sharedGap))
            {
                throw new ArgumentOutOfRangeException(nameof(sharedGap));
            }

            if (!(hornCallRadius >= 0f) || float.IsInfinity(hornCallRadius))
            {
                throw new ArgumentOutOfRangeException(nameof(hornCallRadius));
            }

            UltimateMax = ultimateMax;
            SharedGap = sharedGap;
            Frenzy = frenzy ?? throw new ArgumentNullException(nameof(frenzy));
            FrenzyDamageMultiplier = CheckMultiplier(frenzyDamageMultiplier, nameof(frenzyDamageMultiplier));
            FrenzyFireRateMultiplier = CheckMultiplier(frenzyFireRateMultiplier, nameof(frenzyFireRateMultiplier));
            FrenzyChargesGauge = frenzyChargesGauge;
            HornCall = hornCall ?? throw new ArgumentNullException(nameof(hornCall));
            HornCallMoveSpeedMultiplier =
                CheckMultiplier(hornCallMoveSpeedMultiplier, nameof(hornCallMoveSpeedMultiplier));
            HornCallReloadSpeedMultiplier =
                CheckMultiplier(hornCallReloadSpeedMultiplier, nameof(hornCallReloadSpeedMultiplier));
            HornCallRadius = hornCallRadius;
        }

        private static float CheckMultiplier(float value, string name)
        {
            // 유한한 양수만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(value > 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }
    }
}
