using System;

namespace Game.Core
{
    /// <summary>
    /// 공격 하나의 수치. 플레이어 무기와 적 공격이 같이 쓴다. 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class AttackDefinition
    {
        /// <summary>머리 배율의 상한. 피해 계산(Attack)에서 decimal로 바꿀 때 넘치지 않게 막는다.</summary>
        public const float MaxHeadshotMultiplier = 100f;

        /// <summary>한 번 맞힐 때의 피해량. 1 이상.</summary>
        public int Damage { get; }

        /// <summary>공격 사이 최소 간격, 초. 0 초과.</summary>
        public float FireInterval { get; }

        /// <summary>사거리, m. 이보다 먼 명중은 피해를 주지 않는다. 0 초과.</summary>
        public float Range { get; }

        /// <summary>탄창 크기. 0이면 탄창 없음(탄이 줄지 않는다. 예: 도끼).</summary>
        public int MagazineSize { get; }

        /// <summary>재장전 시간, 초. 탄창이 있을 때만 의미가 있다.</summary>
        public float ReloadTime { get; }

        /// <summary>연사할수록 벌어지는 탄 퍼짐. null이면 퍼짐 없음(늘 조준선으로 쏜다).</summary>
        public AttackSpread Spread { get; }

        /// <summary>머리(HitZone.Head)를 맞혔을 때 곱하는 배율. 1이면 몸과 같다. DamageFalloff.SmallestMultiplier 이상 MaxHeadshotMultiplier 이하.</summary>
        public float HeadshotMultiplier { get; }

        /// <summary>거리별 피해 감소. null이면 사거리 안에서 거리와 상관없이 같은 피해(저격총처럼 따로 계산하는 무기도 null로 둔다).</summary>
        public DamageFalloff Falloff { get; }

        /// <summary>
        /// spread, headshotMultiplier, falloff는 생략하면 퍼짐 없음, 머리 1배, 거리 감소 없음이다(이 셋이 생기기 전과 같다).
        /// </summary>
        public AttackDefinition(int damage, float fireInterval, float range, int magazineSize, float reloadTime,
            AttackSpread spread = null, float headshotMultiplier = 1f, DamageFalloff falloff = null)
        {
            if (damage < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(damage));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(fireInterval > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(fireInterval));
            }

            if (!(range > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(range));
            }

            if (magazineSize < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(magazineSize));
            }

            // 탄창이 있으면 재장전에 시간이 걸려야 한다. 탄창이 없으면 재장전 시간은 쓰지 않으므로 0도 받는다.
            if (magazineSize > 0 ? !(reloadTime > 0f) : !(reloadTime >= 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(reloadTime));
            }

            if (!(headshotMultiplier >= DamageFalloff.SmallestMultiplier && headshotMultiplier <= MaxHeadshotMultiplier))
            {
                throw new ArgumentOutOfRangeException(nameof(headshotMultiplier));
            }

            Damage = damage;
            FireInterval = fireInterval;
            Range = range;
            MagazineSize = magazineSize;
            ReloadTime = reloadTime;
            Spread = spread;
            HeadshotMultiplier = headshotMultiplier;
            Falloff = falloff;
        }
    }
}
