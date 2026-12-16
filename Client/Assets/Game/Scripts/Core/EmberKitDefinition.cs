using System;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 궁극기 게이지와 스킬 수치. 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class EmberKitDefinition
    {
        /// <summary>궁극기 게이지 최대치. 1 이상.</summary>
        public int UltimateMax { get; }

        /// <summary>공용 간격, 초. 어느 스킬이든 쓰면 이 시간 동안 다른 스킬도 못 쓴다. 0이면 없다.</summary>
        public float SharedGap { get; }

        /// <summary>뿔 들이받기(스킬 1)의 재사용 대기와 지속 시간(돌진하는 시간).</summary>
        public AbilityDefinition Charge { get; }

        /// <summary>돌진 속도, m/s. 0 초과.</summary>
        public float ChargeSpeed { get; }

        /// <summary>돌진 판정 반경, m. 돌진 중 엠버에서 이 거리 안의 적이 닿는다(피해를 받고 끌려간다). 0 이상.</summary>
        public float ChargeHitRadius { get; }

        /// <summary>밀어내는 거리, m. 돌진이 끝날 때 끌고 가던 적을 이만큼 민다. 0 이상.</summary>
        public float PushDistance { get; }

        /// <summary>
        /// 밀어내는 방향의 최대 각도, 도. 0~90. 돌진 경로의 중심선에서 판정 반경만큼 치우친 적이 돌진 방향에서 이 각도만큼
        /// 옆으로 기운 대각선으로 밀린다(ChargePushRule). 클라 제안의 임시 값이다(#127). 기본 30.
        /// </summary>
        public float PushMaxAngle { get; }

        /// <summary>
        /// 밀리던 적이 벽이나 상자에 막혔을 때 주는 추가 피해(스킬 피해). 0이면 주지 않는다. 0 이상.
        /// 기획서에 수치가 없는 임시 값이다(#127). 기본 10.
        /// </summary>
        public int PushBlockedDamage { get; }

        /// <summary>밀리던 적이 벽이나 상자에 막혔을 때 기절시키는 시간, 초. 0이면 기절시키지 않는다. 0 이상. 기본 2(기획서).</summary>
        public float PushBlockedStunDuration { get; }

        /// <summary>
        /// 끌고 가는 적의 옆 간격 배율. 닿은 순간 엠버와의 옆 간격에 이 값을 곱한 자리로 끌고 간다(ChargeCarryRule). 0 이상.
        /// 임시 값이다(#127). 기본 0.8.
        /// </summary>
        public float CarrySideFactor { get; }

        /// <summary>
        /// 끌고 가는 적을 정한 자리로 옮기는 지수 보정의 시간 상수, 초(ChargeCarryRule.Smooth). 0이면 바로 그 자리. 0 이상.
        /// 임시 값이다(#127). 기본 0.1.
        /// </summary>
        public float CarrySmoothTime { get; }

        /// <summary>
        /// 돌진 중 상자(파괴 가능한 물체)를 부술 때 잠깐 멈추는 시간, 초. 멈춘 동안에도 돌진 시간은 흐르고 이동만 하지 않으므로,
        /// 상자 하나에 닿으면 돌진 거리가 ChargeSpeed × 이 값만큼 줄어든다. 0이면 멈추지 않고 지나간다. 0 이상.
        /// 임시 값이다(#127). 기본 0.03.
        /// </summary>
        public float ChargeCrateHitPause { get; }

        /// <summary>밀어내는 시간, 초. 이 시간 동안 나눠 민다. 0이면 한 번에 민다(뜨지 않는다). 0 이상.</summary>
        public float PushDuration { get; }

        /// <summary>
        /// 밀어낼 때 뜨는 높이(포물선의 정점), m. 0 이상. 0이면(또는 PushDuration이 0이면) 뜨지 않고 수평으로만 밀린다.
        /// 평지에서 PushDuration 동안 PushDistance를 가며 이 높이까지 떴다가 내려온다(LaunchArc). 임시 값이다(#159).
        /// 규칙 계층의 기본은 0이고, 엠버의 값(0.5)은 EmberKitAsset에 있다.
        /// </summary>
        public float PushHeight { get; }

        /// <summary>
        /// 돌진 처음부터 끝까지 끌려온 적이 밀려나는 세기의 비율. 0~1. 끌려간 시간이 길수록 끝 밀림의 세기가 1에서 이 값까지
        /// 선형으로 줄어든다(ChargePushRule.Scale). 1이면 끌려간 시간과 무관하게 모두 같은 세기다. 임시 값이다(#159).
        /// 규칙 계층의 기본은 1이고, 엠버의 값(0.3)은 EmberKitAsset에 있다.
        /// </summary>
        public float PushMinScale { get; }

        /// <summary>돌진에 맞은 적에게 주는 피해(스킬 피해). 0이면 주지 않는다. 0 이상.</summary>
        public int ChargeDamage { get; }

        /// <summary>
        /// 돌진이 벽에 막혀 끝나는 각도, 도. 0~90. 돌진 방향과 벽면이 마주 보는 각도가 이 이하일 때 끝난다(ChargeWallRule).
        /// 기획서에 없는 임시 값이다. 기본 45.
        /// </summary>
        public float ChargeWallStopAngle { get; }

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

        /// <summary>
        /// 방울 호령의 최대 시전 시간, 초. 0 이상. 쓰면(키를 누르면) 시전이 시작되고, 바깥 계층이 EmberKit.ReleaseHornCall을 부를 때
        /// (엠버 몸의 호령 동작에서 팔이 내려오는 순간의 애니메이션 이벤트) 효과가 걸린다. 이 시간 안에 부르지 않으면 이 시간이 지난
        /// Tick에 EmberKit이 스스로 건다(애니메이터가 없거나 꺼졌거나 동작이 미뤄져도 효과가 사라지지 않게).
        /// 0이면 쓰는 순간 바로 건다.
        /// </summary>
        public float HornCallWindUp { get; }

        public EmberKitDefinition(int ultimateMax, float sharedGap,
            AbilityDefinition charge, float chargeSpeed, float chargeHitRadius, float pushDistance,
            float pushDuration, int chargeDamage,
            AbilityDefinition frenzy, float frenzyDamageMultiplier, float frenzyFireRateMultiplier,
            bool frenzyChargesGauge,
            AbilityDefinition hornCall, float hornCallMoveSpeedMultiplier, float hornCallReloadSpeedMultiplier,
            float hornCallRadius, float chargeWallStopAngle = 45f, float pushMaxAngle = 30f,
            int pushBlockedDamage = 10, float pushBlockedStunDuration = 2f, float carrySideFactor = 0.8f,
            float carrySmoothTime = 0.1f, float chargeCrateHitPause = 0.03f, float pushHeight = 0f,
            float pushMinScale = 1f, float hornCallWindUp = 0f)
        {
            if (ultimateMax < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(ultimateMax));
            }

            if (chargeDamage < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(chargeDamage));
            }

            UltimateMax = ultimateMax;
            SharedGap = CheckNonNegative(sharedGap, nameof(sharedGap));
            Charge = charge ?? throw new ArgumentNullException(nameof(charge));
            ChargeSpeed = CheckPositive(chargeSpeed, nameof(chargeSpeed));
            ChargeHitRadius = CheckNonNegative(chargeHitRadius, nameof(chargeHitRadius));
            PushDistance = CheckNonNegative(pushDistance, nameof(pushDistance));
            PushDuration = CheckNonNegative(pushDuration, nameof(pushDuration));
            ChargeDamage = chargeDamage;
            Frenzy = frenzy ?? throw new ArgumentNullException(nameof(frenzy));
            FrenzyDamageMultiplier = CheckPositive(frenzyDamageMultiplier, nameof(frenzyDamageMultiplier));
            FrenzyFireRateMultiplier = CheckPositive(frenzyFireRateMultiplier, nameof(frenzyFireRateMultiplier));
            FrenzyChargesGauge = frenzyChargesGauge;
            HornCall = hornCall ?? throw new ArgumentNullException(nameof(hornCall));
            HornCallMoveSpeedMultiplier = CheckPositive(hornCallMoveSpeedMultiplier,
                nameof(hornCallMoveSpeedMultiplier));
            HornCallReloadSpeedMultiplier = CheckPositive(hornCallReloadSpeedMultiplier,
                nameof(hornCallReloadSpeedMultiplier));
            HornCallRadius = CheckNonNegative(hornCallRadius, nameof(hornCallRadius));
            if (!(chargeWallStopAngle >= 0f && chargeWallStopAngle <= 90f))
            {
                throw new ArgumentOutOfRangeException(nameof(chargeWallStopAngle));
            }

            ChargeWallStopAngle = chargeWallStopAngle;
            if (!(pushMaxAngle >= 0f && pushMaxAngle <= 90f))
            {
                throw new ArgumentOutOfRangeException(nameof(pushMaxAngle));
            }

            if (pushBlockedDamage < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pushBlockedDamage));
            }

            PushMaxAngle = pushMaxAngle;
            PushBlockedDamage = pushBlockedDamage;
            PushBlockedStunDuration = CheckNonNegative(pushBlockedStunDuration, nameof(pushBlockedStunDuration));
            CarrySideFactor = CheckNonNegative(carrySideFactor, nameof(carrySideFactor));
            CarrySmoothTime = CheckNonNegative(carrySmoothTime, nameof(carrySmoothTime));
            ChargeCrateHitPause = CheckNonNegative(chargeCrateHitPause, nameof(chargeCrateHitPause));
            PushHeight = CheckNonNegative(pushHeight, nameof(pushHeight));
            if (!(pushMinScale >= 0f && pushMinScale <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(pushMinScale));
            }

            PushMinScale = pushMinScale;
            HornCallWindUp = CheckNonNegative(hornCallWindUp, nameof(hornCallWindUp));
        }

        private static float CheckPositive(float value, string name)
        {
            // 유한한 양수만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(value > 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }

        private static float CheckNonNegative(float value, string name)
        {
            // 유한한 0 이상만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(value >= 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }
    }
}
