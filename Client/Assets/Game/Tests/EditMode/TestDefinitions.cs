namespace Game.Core.Tests
{
    /// <summary>테스트에서 쓰는 세 가지 유닛 설정, 두 가지 공격 설정, 엠버 스킬 설정.</summary>
    internal static class TestDefinitions
    {
        public const int MaxHealth = 100;
        public const float PlayerReviveDelay = 10f;

        /// <summary>플레이어: 10초 뒤 팀 부활 지점에서 절반 체력으로 자동 부활.</summary>
        public static UnitDefinition Player()
        {
            return new UnitDefinition(MaxHealth, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: PlayerReviveDelay, revivePoint: RevivePointRule.TeamRevivePoint,
                reviveHealthRatio: 0.5f);
        }

        public const float PlayerReviveInvincibleDuration = 3f;

        /// <summary>부활 직후 무적이 있는 플레이어: Player()와 같고, 부활하면 3초 동안 피해를 받지 않는다.</summary>
        public static UnitDefinition InvinciblePlayer()
        {
            return new UnitDefinition(MaxHealth, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: PlayerReviveDelay, revivePoint: RevivePointRule.TeamRevivePoint,
                reviveHealthRatio: 0.5f, reviveInvincibleDuration: PlayerReviveInvincibleDuration);
        }

        /// <summary>보스: 쓰러진 채 남고, 바깥에서 부활시키면 쓰러진 자리에서 최대 체력으로 부활.</summary>
        public static UnitDefinition Boss()
        {
            return new UnitDefinition(MaxHealth, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }

        /// <summary>일반 몹: 쓰러지면 즉시 제거.</summary>
        public static UnitDefinition Mob()
        {
            return new UnitDefinition(MaxHealth, removeOnDowned: true, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }

        public const int RifleDamage = 15;
        public const float RifleFireInterval = 0.125f;
        public const float RifleRange = 60f;
        public const int RifleMagazineSize = 30;
        public const float RifleReloadTime = 2f;

        /// <summary>돌격소총: 엠버 돌격소총의 수치(기획서 v0.9.1). 탄창이 있다.</summary>
        public static AttackDefinition Rifle()
        {
            return new AttackDefinition(RifleDamage, RifleFireInterval, RifleRange, RifleMagazineSize,
                RifleReloadTime);
        }

        public const float RifleSpreadPerShot = 0.15f;
        public const float RifleMaxSpread = 1.5f;
        public const float RifleSpreadRecoveryDelay = 0.3f;
        public const float RifleSpreadRecoveryRate = 3f;
        public const float RifleHeadshotMultiplier = 1.5f;
        public const float RifleFalloffStart = 30f;
        public const float RifleFalloffEnd = 60f;
        public const float RifleFalloffMin = 0.5f;

        /// <summary>
        /// 탄 퍼짐, 머리 피해, 거리별 피해 감소까지 넣은 엠버 돌격소총(#99 임시 값, 데이터 에셋 EmberRifle과 같다).
        /// range를 바꾸면 사거리만 바뀐다(거리 감소의 60m 뒤를 보려고).
        /// </summary>
        public static AttackDefinition RifleWithModifiers(float range = RifleRange, int damage = RifleDamage)
        {
            return new AttackDefinition(damage, RifleFireInterval, range, RifleMagazineSize, RifleReloadTime,
                new AttackSpread(RifleSpreadPerShot, RifleMaxSpread, RifleSpreadRecoveryDelay,
                    RifleSpreadRecoveryRate),
                RifleHeadshotMultiplier,
                new DamageFalloff(RifleFalloffStart, RifleFalloffEnd, RifleFalloffMin));
        }

        public const int AxeDamage = 25;
        public const float AxeFireInterval = 1f;
        public const float AxeRange = 2f;

        /// <summary>도끼: 적의 근접 공격. 탄창이 없다.</summary>
        public static AttackDefinition Axe()
        {
            return new AttackDefinition(AxeDamage, AxeFireInterval, AxeRange, magazineSize: 0, reloadTime: 0f);
        }

        public const int EmberUltimateMax = 4300;
        public const float EmberSharedGap = 0f;
        public const float ChargeCooldown = 8f;
        public const float ChargeDuration = 0.4f;
        public const float ChargeSpeed = 20f;
        public const float ChargeHitRadius = 1.5f;
        public const float PushDistance = 2.5f;
        public const float PushDuration = 0.25f;

        /// <summary>임시 값(#159): 끝날 때 밀어내며 뜨는 높이. EmberKit.asset의 값이고, TestDefinitions.EmberKit에는 넣지 않는다(규칙 계층은 쓰지 않는다).</summary>
        public const float PushHeight = 0.5f;

        /// <summary>임시 값(#159): 돌진 처음부터 끝까지 끌려온 적이 밀려나는 세기의 비율. EmberKit.asset의 값이고, TestDefinitions.EmberKit의 기본은 1(줄이지 않는다)이다.</summary>
        public const float PushMinScale = 0.3f;

        /// <summary>임시 값(#127): 미는 방향의 최대 각도, 막혔을 때의 추가 피해. 기절 2초는 기획서 값.</summary>
        public const float PushMaxAngle = 30f;
        public const int PushBlockedDamage = 10;
        public const float PushBlockedStunDuration = 2f;
        public const int ChargeDamage = 30;
        public const float FrenzyCooldown = 0f;
        public const float FrenzyDuration = 8f;
        public const float FrenzyDamageMultiplier = 1.3f;
        public const float FrenzyFireRateMultiplier = 1.5f;
        public const float HornCallCooldown = 14f;
        public const float HornCallDuration = 6f;
        public const float HornCallMoveSpeedMultiplier = 1.2f;
        public const float HornCallReloadSpeedMultiplier = 1.3f;
        public const float HornCallRadius = 10f;

        /// <summary>임시 값(#219): 방울 호령 시전 시간. 호령 클립의 이벤트 시각과 같다. EmberKit.asset의 값이고, TestDefinitions.EmberKit의 기본은 0(누르는 순간 건다)이다.</summary>
        public const float HornCallWindUp = 0.7666667f;

        /// <summary>기획서에 없는 임시 값(벽에 막혀 돌진이 끝나는 각도).</summary>
        public const float ChargeWallStopAngle = 45f;

        /// <summary>임시 값(#127): 돌진 중 상자를 부술 때 잠깐 멈추는 시간.</summary>
        public const float ChargeCrateHitPause = 0.03f;

        /// <summary>
        /// 엠버 스킬: 기획서 v0.9.1 수치. 공용 간격, 폭주 중 게이지 충전, 돌진 피해, 폭주 재사용 대기, 호령 최대 시전 시간만 바꿀 수 있다.
        /// 호령 최대 시전 시간의 기본은 0(누르는 순간 건다)이다.
        /// </summary>
        public static EmberKitDefinition EmberKit(float sharedGap = EmberSharedGap, bool frenzyChargesGauge = false,
            int chargeDamage = ChargeDamage, float frenzyCooldown = FrenzyCooldown,
            float chargeCrateHitPause = ChargeCrateHitPause, float pushMinScale = 1f, float hornCallWindUp = 0f)
        {
            return new EmberKitDefinition(EmberUltimateMax, sharedGap,
                new AbilityDefinition(ChargeCooldown, ChargeDuration), ChargeSpeed, ChargeHitRadius, PushDistance,
                PushDuration, chargeDamage,
                new AbilityDefinition(frenzyCooldown, FrenzyDuration), FrenzyDamageMultiplier,
                FrenzyFireRateMultiplier, frenzyChargesGauge,
                new AbilityDefinition(HornCallCooldown, HornCallDuration), HornCallMoveSpeedMultiplier,
                HornCallReloadSpeedMultiplier, HornCallRadius, ChargeWallStopAngle, PushMaxAngle, PushBlockedDamage,
                PushBlockedStunDuration, chargeCrateHitPause: chargeCrateHitPause, pushMinScale: pushMinScale,
                hornCallWindUp: hornCallWindUp);
        }
    }
}
