using System;

namespace Game.Core
{
    /// <summary>
    /// 캐릭터 하나의 궁극기 게이지. 시간이 흐르면 초당 AutoChargePerSecond씩 저절로 차고(Tick),
    /// 주인이 일반 공격(DamageKind.NormalAttack)으로 입힌 피해 1당 1씩 더 찬다.
    /// 스킬, 지형 장치 피해로는 차지 않는다. 주인 유닛과 별개 객체라 쓰러지고 부활해도 값이 유지된다.
    /// 막혀 있거나(ChargeBlocked, 궁극기 효과 중) 주인이 쓰러져 있거나 빠졌으면 자동 충전과 피해 충전 모두 멈춘다.
    /// 만들 때 UnitRegistry.UnitDamaged를 듣는다. 입힌 피해는 DamageInfo.Amount(요청한 피해량)로 센다.
    /// </summary>
    public sealed class UltimateGauge
    {
        /// <summary>자동 충전 기본값, 초당. 기획서 v0.9.5: 모든 캐릭터가 매초 5씩 찬다.</summary>
        public const int DefaultAutoChargePerSecond = 5;

        // 프레임 길이의 float 오차로 정수 경계 바로 아래에 걸려 1이 덜 차는 일을 막는 여유. 1의 1만분의 1이다.
        private const double AutoChargeEpsilon = 1e-4;

        public Unit Owner { get; }

        /// <summary>최대치. 1 이상.</summary>
        public int Max { get; private set; }

        /// <summary>지금 값. 0과 Max 사이.</summary>
        public int Current { get; private set; }

        public bool IsFull => Current >= Max;

        /// <summary>자동 충전량, 초당. 0 이상. 0이면 저절로 차지 않는다.</summary>
        public int AutoChargePerSecond { get; }

        /// <summary>true이면 차지 않는다. 궁극기 효과 중에 게이지를 막을 때 쓴다.</summary>
        public bool ChargeBlocked { get; set; }

        /// <summary>Current가 바뀌었다.</summary>
        public event Action<UltimateGauge> Changed;

        // 자동 충전에서 아직 정수가 되지 않은 몫(0 이상 1 미만 근처). 프레임마다 남은 몫을 넘겨 프레임 길이와 상관없이 정확히 찬다.
        private double autoChargeRemainder;

        public UltimateGauge(UnitRegistry registry, Unit owner, int max,
            int autoChargePerSecond = DefaultAutoChargePerSecond)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (max < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }

            if (autoChargePerSecond < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(autoChargePerSecond));
            }

            Max = max;
            AutoChargePerSecond = autoChargePerSecond;
            registry.UnitDamaged += (_, damage) => Charge(damage);
        }

        /// <summary>
        /// 최대치를 바꾼다(플레이 중 수치 조정, #158). 1 이상. 지금 값은 그대로 두되 새 최대치를 넘으면 최대치로 맞춘다.
        /// 값이 달라졌으면 Changed를 올린다.
        /// </summary>
        public void SetMax(int max)
        {
            if (max < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }

            if (max == Max)
            {
                return;
            }

            Max = max;
            if (Current >= max)
            {
                Current = max;
                autoChargeRemainder = 0d;
            }

            Changed?.Invoke(this);
        }

        /// <summary>
        /// 피해 하나를 센다. 주인이 입힌 일반 공격 피해이고, 막혀 있지 않고 주인이 살아 있을(쓰러지거나 빠지지 않았을) 때만 Amount만큼 차며, Max에서 멈춘다.
        /// 보통은 UnitRegistry.UnitDamaged가 부르므로 직접 부를 일은 없다.
        /// </summary>
        public void Charge(DamageInfo damage)
        {
            if (damage.Attacker != Owner || damage.Kind != DamageKind.NormalAttack || damage.Amount <= 0
                || !CanCharge)
            {
                return;
            }

            Add(damage.Amount);
        }

        /// <summary>
        /// 시간을 흘려 자동 충전한다. 초당 AutoChargePerSecond이고, 정수가 되지 않은 몫은 다음 Tick으로 넘긴다.
        /// 막혀 있거나 주인이 쓰러져 있거나 빠졌으면 차지 않고 그 시간은 버린다. 가득 차 있으면 남은 몫도 버린다.
        /// 0 이하나 NaN, 무한대는 무시한다. 보통은 AbilitySet.Tick이 부르므로 직접 부를 일은 없다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime) || AutoChargePerSecond == 0 || !CanCharge)
            {
                return;
            }

            autoChargeRemainder += (double)deltaTime * AutoChargePerSecond;
            var whole = Math.Floor(autoChargeRemainder + AutoChargeEpsilon);
            if (whole < 1d)
            {
                return;
            }

            autoChargeRemainder -= whole;
            Add(whole >= Max ? Max : (int)whole);
        }

        // 차도 되는 때인지. 막혀 있지 않고, 주인이 살아 있고 빠지지 않았고, 가득 차지 않았다.
        private bool CanCharge => !ChargeBlocked && Owner.State == UnitLifeState.Alive && !Owner.IsRemoved && !IsFull;

        private void Add(int amount)
        {
            // amount가 아주 커도 넘치지 않게 남은 양과 비교한다.
            Current = amount >= Max - Current ? Max : Current + amount;
            if (IsFull)
            {
                autoChargeRemainder = 0d;
            }

            Changed?.Invoke(this);
        }

        /// <summary>가득 차 있으면 0으로 비우고 true(자동 충전의 남은 몫도 버려 0에서 다시 찬다). 아니면 아무 일도 하지 않고 false.</summary>
        public bool TryConsume()
        {
            if (!IsFull)
            {
                return false;
            }

            Current = 0;
            autoChargeRemainder = 0d;
            Changed?.Invoke(this);
            return true;
        }
    }
}
