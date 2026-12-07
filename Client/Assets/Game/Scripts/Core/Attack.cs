using System;

namespace Game.Core
{
    /// <summary>
    /// 유닛 하나가 가진 공격 하나의 진행 상태(발사 간격, 탄, 재장전). 플레이어 무기와 적 공격이 같이 쓴다.
    /// 시간은 Tick으로만 흐른다.
    /// 누구를 맞혔는지(판정)는 호출하는 쪽이 정하고, 이 클래스는 쏠 수 있는지와 피해를 얼마나 줄지만 정한다.
    /// 흐름: <c>if (attack.TryFire()) { /* 판정 */ attack.ApplyHit(target, distance); }</c>
    /// </summary>
    public sealed class Attack
    {
        public Unit Owner { get; }
        public AttackDefinition Definition { get; }

        /// <summary>남은 탄. 탄창 없는 공격이면 늘 0이고 의미 없다.</summary>
        public int Ammo { get; private set; }

        public bool IsReloading { get; private set; }

        /// <summary>피해 배율. 기본 1, 0 초과.</summary>
        public float DamageMultiplier
        {
            get => damageMultiplier;
            set => damageMultiplier = CheckMultiplier(value);
        }

        /// <summary>연사 배율. 발사 간격 = FireInterval / 이 값. 기본 1, 0 초과.</summary>
        public float FireRateMultiplier
        {
            get => fireRateMultiplier;
            set => fireRateMultiplier = CheckMultiplier(value);
        }

        /// <summary>
        /// 재장전 속도 배율. 재장전 시간 = ReloadTime / 이 값. 기본 1, 0 초과.
        /// 재장전을 시작할 때 시간을 정하므로, 재장전 중에 바꾸면 다음 재장전부터 반영된다.
        /// </summary>
        public float ReloadSpeedMultiplier
        {
            get => reloadSpeedMultiplier;
            set => reloadSpeedMultiplier = CheckMultiplier(value);
        }

        /// <summary>
        /// 탄을 쓰지 않게 하는 효과의 수. 0이면 쏠 때마다 탄 1발을 쓴다. 1 이상이면 탄을 쓰지 않고, 탄이 0이어도 쏠 수 있으며,
        /// 빈 탄창으로 쏘려 해도 재장전을 시작하지 않는다. 재장전 중에는 여전히 쏘지 못한다.
        /// 배율처럼 효과가 켜질 때 1 올리고 꺼질 때 1 내린다(겹쳐도 되돌릴 수 있다). 기본 0, 0 이상.
        /// </summary>
        public int AmmoFreeCount
        {
            get => ammoFreeCount;
            set => ammoFreeCount = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        /// <summary>주인이 살아 있고, 발사 간격이 지났고, 재장전 중이 아니고, 탄이 있는지(탄을 쓰지 않는 중이면 탄은 보지 않는다).</summary>
        public bool CanFire => IsOwnerAlive
                               && cooldownRemaining <= 0f
                               && !IsReloading
                               && (!UsesAmmo || Ammo > 0);

        /// <summary>한 발을 쐈다. 탄과 발사 간격은 이미 쓴 상태다.</summary>
        public event Action<Attack> Fired;

        public event Action<Attack> ReloadStarted;

        /// <summary>재장전이 끝나 탄창이 가득 찼다.</summary>
        public event Action<Attack> Reloaded;

        private bool HasMagazine => Definition.MagazineSize > 0;
        private bool UsesAmmo => HasMagazine && ammoFreeCount == 0;
        private bool IsOwnerAlive => Owner.State == UnitLifeState.Alive && !Owner.IsRemoved;
        private float CurrentFireInterval => Definition.FireInterval / fireRateMultiplier;

        private float damageMultiplier = 1f;
        private float fireRateMultiplier = 1f;
        private float reloadSpeedMultiplier = 1f;
        private int ammoFreeCount;

        // 다음 발사까지 남은 시간. 0 이하이면 쏠 수 있다. 음수는 지난 프레임에서 넘친 시간으로, 다음 발사에 이월된다.
        private float cooldownRemaining;
        private float reloadRemaining;

        public Attack(Unit owner, AttackDefinition definition)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Ammo = definition.MagazineSize;
        }

        /// <summary>
        /// 한 발을 쏜다. 쏠 수 있으면 탄 1발(AmmoFreeCount가 1 이상이면 쓰지 않는다)과 발사 간격을 쓰고 Fired를 올린 뒤 true.
        /// 쏠 수 없으면 false. 이때 탄을 쓰는 중이고 탄창이 비어 있으면 재장전을 시작한다.
        /// 한 번에 한 발만 쏜다. 누르고 있는 동안 프레임마다 한 번 부른다.
        /// </summary>
        public bool TryFire()
        {
            if (!CanFire)
            {
                // 마지막 탄을 쏜 직후가 아니라, 빈 탄창으로 다시 쏘려 할 때 재장전을 시작한다.
                if (UsesAmmo && Ammo == 0)
                {
                    StartReload();
                }

                return false;
            }

            // 넘친 시간(음수)에 더하므로, 누르고 있으면 프레임 속도와 상관없이 평균 연사 속도가 맞는다.
            cooldownRemaining += CurrentFireInterval;
            if (UsesAmmo)
            {
                Ammo--;
            }

            Fired?.Invoke(this);
            return true;
        }

        /// <summary>
        /// 재장전을 시작한다. 탄창이 있고, 덜 찼고, 재장전 중이 아니고, 주인이 살아 있을 때만 시작하고 true.
        /// 재장전 시간은 시작할 때의 ReloadSpeedMultiplier로 정한다.
        /// </summary>
        public bool StartReload()
        {
            if (!HasMagazine || Ammo >= Definition.MagazineSize || IsReloading || !IsOwnerAlive)
            {
                return false;
            }

            IsReloading = true;
            reloadRemaining = Definition.ReloadTime / reloadSpeedMultiplier;
            ReloadStarted?.Invoke(this);
            return true;
        }

        /// <summary>
        /// 시간을 흘려 발사 간격과 재장전을 진행한다. 0 이하나 NaN은 무시한다.
        /// 재장전은 주인이 쓰러져도 멈추지 않는다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            // 남은 간격이 있을 때만 줄인다. 그래서 0 아래로 넘친 만큼(최대 한 프레임)만 다음 발사에 이월되고,
            // 쉬는 동안에는 쌓이지 않는다. 한 프레임이 아주 길어도(멈춤 등) 이월은 발사 간격 하나를 넘지 않게 한다.
            if (cooldownRemaining > 0f)
            {
                cooldownRemaining = Math.Max(cooldownRemaining - deltaTime, -CurrentFireInterval);
            }

            if (IsReloading)
            {
                reloadRemaining -= deltaTime;
                if (reloadRemaining <= 0f)
                {
                    IsReloading = false;
                    reloadRemaining = 0f;
                    Ammo = Definition.MagazineSize;
                    Reloaded?.Invoke(this);
                }
            }
        }

        /// <summary>
        /// 판정 결과를 받아 피해를 준다. 피해 정보는 (Damage × DamageMultiplier, NormalAttack, Owner)이다.
        /// distance는 주인에서 명중 지점(범위 공격이면 터진 지점)까지의 거리, m.
        /// 발사 간격, 탄, 주인의 상태는 보지 않는다. 투척물처럼 쏜 뒤 날아가서 맞는 공격은
        /// 맞는 순간 주인이 쓰러졌거나 다음 발사 간격 중일 수 있기 때문이다. 쏠 수 있는지는 TryFire가 정한다.
        /// </summary>
        public AttackHitResult ApplyHit(IDamageable target, float distance)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (!target.CanBeDamaged)
            {
                return AttackHitResult.TargetCannotBeDamaged;
            }

            if (target.Team == Owner.Team)
            {
                return AttackHitResult.SameTeam;
            }

            // 조건을 뒤집어 써서 NaN도 거부한다.
            if (!(distance <= Definition.Range))
            {
                return AttackHitResult.OutOfRange;
            }

            target.TakeDamage(new DamageInfo(ScaledDamage(), DamageKind.NormalAttack, Owner));
            return AttackHitResult.Applied;
        }

        /// <summary>
        /// 실제로 줄 피해. Damage × DamageMultiplier를 반올림한다(.5는 올림). 1보다 작으면 1.
        /// 배율이 곱해진 피해의 반올림 규칙은 여기 한 곳에만 둔다.
        /// </summary>
        private int ScaledDamage()
        {
            // 아주 큰 배율은 먼저 double로 걸러낸다. 배율은 유한한 양수면 다 받으므로(1e30 등) 그대로 decimal로 바꾸면
            // 약 7.9e28을 넘을 때 OverflowException이 난다. Damage가 1 이상이라 곱이 int.MaxValue보다 작으면 배율도 decimal 범위 안이다.
            if ((double)Definition.Damage * damageMultiplier >= int.MaxValue)
            {
                return int.MaxValue;
            }

            // float 배율은 1.3f가 1.29999995이고 곱하고 나누며 오차가 더 붙는다. double로 곱하면 15 × 1.3이 19.4999…가 되고,
            // 소수 자리에서 반올림한 double도 0.29처럼 십진수로 정확히 나타낼 수 없어 50 × 0.29가 14.4999…가 된다.
            // 그래서 decimal로 계산한다. (decimal)float는 유효숫자 7자리로 바꾸므로 1.29999995f가 정확히 1.3이 되고,
            // 기획 배율은 소수 넷째 자리까지라 넷째 자리 반올림이 곱하고 나누며 쌓인 오차를 없앤다. 그러면 .5가 정확히 .5다.
            var multiplier = Math.Round((decimal)damageMultiplier, 4);

            // .5는 0에서 먼 쪽으로 올린다(기본값인 은행가 반올림이면 4.5가 4, 12.5가 12가 된다).
            var scaled = Math.Round(Definition.Damage * multiplier, MidpointRounding.AwayFromZero);

            // 위의 double 검사를 지나도 배율을 넷째 자리로 올리면 곱이 int.MaxValue를 넘을 수 있다.
            // decimal을 int로 바꿀 때 넘치면 예외가 나므로 한 번 더 막는다.
            if (scaled >= int.MaxValue)
            {
                return int.MaxValue;
            }

            return Math.Max(1, (int)scaled);
        }

        private static float CheckMultiplier(float value)
        {
            // 유한한 양수만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(value > 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            return value;
        }
    }
}
