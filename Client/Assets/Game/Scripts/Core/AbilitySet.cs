using System;

namespace Game.Core
{
    /// <summary>
    /// 캐릭터 하나의 스킬 1, 스킬 2, 궁극기 묶음. 쓸 수 있는지를 정한다.
    /// 조건: 주인이 살아 있고, 공용 간격이 끝났고, 그 자리의 재사용 대기가 끝났고 효과가 꺼져 있고, 궁극기는 게이지가 가득.
    /// 공용 간격: 어느 자리든 쓰면 SharedGap초 동안 모든 자리를 못 쓴다. 켜져 있는 다른 효과와는 상관없다.
    /// 비어 있는 자리(null)는 쓸 수 없다. 쓰러져 있는 동안은 못 쓴다. 이 클래스는 켜진 스킬을 끄지 않고, 꺼진 스킬의 재사용 대기는 쓰러져 있는 동안에도 흐른다.
    /// 재사용 대기는 각 스킬의 효과가 끝난 순간부터 센다(Ability). 공용 간격은 그와 따로, 쓰는 순간부터 센다.
    /// 쓰러지면 본인에게 걸린 효과가 사라지는 규칙은 Unit.AddEffect로 건 효과에 Unit이 적용한다. 효과가 사라질 때 스킬도 끝낼지는
    /// 효과를 내는 쪽이 정한다(엠버: 돌진과 폭주는 끝나고, 호령은 다른 대상이 남아 있으면 지속 시간까지 켜져 있다).
    /// </summary>
    public sealed class AbilitySet
    {
        public Unit Owner { get; }
        public UltimateGauge Gauge { get; }

        /// <summary>공용 간격, 초. 0이면 없다.</summary>
        public float SharedGap { get; private set; }

        /// <summary>공용 간격 남은 시간, 초.</summary>
        public float SharedGapRemaining { get; private set; }

        private readonly Ability skill1;
        private readonly Ability skill2;
        private readonly Ability ultimate;

        public AbilitySet(Unit owner, UltimateGauge gauge, Ability skill1, Ability skill2, Ability ultimate,
            float sharedGap)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Gauge = gauge ?? throw new ArgumentNullException(nameof(gauge));
            if (gauge.Owner != owner)
            {
                throw new ArgumentException("게이지의 주인이 다르다.", nameof(gauge));
            }

            // 유한한 0 이상만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(sharedGap >= 0f) || float.IsInfinity(sharedGap))
            {
                throw new ArgumentOutOfRangeException(nameof(sharedGap));
            }

            this.skill1 = skill1;
            this.skill2 = skill2;
            this.ultimate = ultimate;
            SharedGap = sharedGap;
        }

        /// <summary>
        /// 공용 간격을 바꾼다(플레이 중 수치 조정, #158). 유한한 0 이상. 세고 있던 남은 시간은 새 값보다 길지 않게만 줄인다.
        /// </summary>
        public void SetSharedGap(float sharedGap)
        {
            if (!(sharedGap >= 0f) || float.IsInfinity(sharedGap))
            {
                throw new ArgumentOutOfRangeException(nameof(sharedGap));
            }

            SharedGap = sharedGap;
            SharedGapRemaining = Math.Min(SharedGapRemaining, sharedGap);
        }

        /// <summary>그 자리의 스킬. 비어 있으면 null.</summary>
        public Ability Get(AbilitySlot slot)
        {
            switch (slot)
            {
                case AbilitySlot.Skill1:
                    return skill1;
                case AbilitySlot.Skill2:
                    return skill2;
                case AbilitySlot.Ultimate:
                    return ultimate;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        public bool CanUse(AbilitySlot slot)
        {
            var ability = Get(slot);
            return ability != null
                   && Owner.State == UnitLifeState.Alive && !Owner.IsRemoved && !Owner.IsStunned
                   && SharedGapRemaining <= 0f
                   && ability.IsReady
                   && (slot != AbilitySlot.Ultimate || Gauge.IsFull);
        }

        /// <summary>쓸 수 있으면 쓰고 true. 궁극기는 게이지를 0으로 비운다. 쓸 수 없으면 false.</summary>
        public bool TryUse(AbilitySlot slot)
        {
            if (!CanUse(slot))
            {
                return false;
            }

            if (slot == AbilitySlot.Ultimate)
            {
                Gauge.TryConsume();
            }

            SharedGapRemaining = SharedGap;
            Get(slot).Activate();
            return true;
        }

        /// <summary>
        /// 시간을 흘려 게이지 자동 충전(UltimateGauge.Tick)과 공용 간격, 각 자리의 재사용 대기, 지속을 진행한다. 0 이하나 NaN은 무시한다.
        /// 게이지를 스킬보다 먼저 흘린다. 궁극기 효과가 이 Tick에 끝나도 그 Tick의 시간은 효과 중이던 시간이라 차지 않는다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            Gauge.Tick(deltaTime);

            if (SharedGapRemaining > 0f)
            {
                SharedGapRemaining = Math.Max(0f, SharedGapRemaining - deltaTime);
            }

            skill1?.Tick(deltaTime);
            skill2?.Tick(deltaTime);
            ultimate?.Tick(deltaTime);
        }
    }
}
