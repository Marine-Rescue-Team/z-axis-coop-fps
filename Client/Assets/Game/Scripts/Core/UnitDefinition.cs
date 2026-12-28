using System;

namespace Game.Core
{
    /// <summary>
    /// 유닛 종류 하나의 데이터. 플레이어, 일반 적, 보스의 차이는 이 값으로만 낸다.
    /// 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class UnitDefinition
    {
        public int MaxHealth { get; }

        /// <summary>true이면 쓰러지는 즉시 게임에서 제거된다. false이면 쓰러진 채 남는다.</summary>
        public bool RemoveOnDowned { get; }

        /// <summary>true이면 쓰러지고 AutoReviveDelay초 뒤 자동으로 부활한다. false이면 바깥에서 부활시킬 때까지 쓰러져 있다.</summary>
        public bool AutoRevive { get; }

        public float AutoReviveDelay { get; }

        /// <summary>자동 부활이나 UnitRegistry.Revive로 되살릴 때의 위치.</summary>
        public RevivePointRule RevivePoint { get; }

        /// <summary>부활 시 체력. 최대 체력에 대한 비율(0 초과 1 이하).</summary>
        public float ReviveHealthRatio { get; }

        /// <summary>부활 시 체력. 최소 1.</summary>
        public int ReviveHealth => Math.Clamp((int)MathF.Round(MaxHealth * ReviveHealthRatio), 1, MaxHealth);

        /// <summary>이동 수치. 이동 규칙은 모든 유닛이 같고 이 값만 다르다.</summary>
        public MotorSettings Movement { get; }

        /// <summary>부활 직후 피해를 받지 않는 시간, 초. 0이면 부활 즉시 피해를 받는다(적은 보통 0).</summary>
        public float ReviveInvincibleDuration { get; }

        /// <summary>true이면 기절하지 않는다(Unit.Stun이 아무 일도 하지 않는다). 기획서: 보스는 기절에 면역.</summary>
        public bool ImmuneToStun { get; }

        /// <summary>true이면 밀리지 않는다(엠버의 돌진에 닿아도 피해만 받고 끌려가거나 날아가지 않는다). 기획서: 보스는 밀리지 않음.</summary>
        public bool ImmuneToPush { get; }

        /// <param name="movement">이동 수치. null이면 MotorSettings.Default를 쓴다.</param>
        public UnitDefinition(int maxHealth, bool removeOnDowned, bool autoRevive, float autoReviveDelay,
            RevivePointRule revivePoint, float reviveHealthRatio, MotorSettings movement = null,
            float reviveInvincibleDuration = 0f, bool immuneToStun = false, bool immuneToPush = false)
        {
            if (maxHealth < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(autoReviveDelay >= 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(autoReviveDelay));
            }

            if (!(reviveHealthRatio > 0f && reviveHealthRatio <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(reviveHealthRatio));
            }

            if (!(reviveInvincibleDuration >= 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(reviveInvincibleDuration));
            }

            MaxHealth = maxHealth;
            RemoveOnDowned = removeOnDowned;
            AutoRevive = autoRevive;
            AutoReviveDelay = autoReviveDelay;
            RevivePoint = revivePoint;
            ReviveHealthRatio = reviveHealthRatio;
            Movement = movement ?? MotorSettings.Default;
            ReviveInvincibleDuration = reviveInvincibleDuration;
            ImmuneToStun = immuneToStun;
            ImmuneToPush = immuneToPush;
        }

        /// <summary>최대 체력만 바꾼 새 정의. 나머지 값은 그대로다(인원별 보정의 보스 체력에 쓴다).</summary>
        public UnitDefinition WithMaxHealth(int maxHealth)
        {
            return new UnitDefinition(maxHealth, RemoveOnDowned, AutoRevive, AutoReviveDelay, RevivePoint,
                ReviveHealthRatio, Movement, ReviveInvincibleDuration, ImmuneToStun, ImmuneToPush);
        }
    }
}
