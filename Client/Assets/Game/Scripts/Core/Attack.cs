using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 유닛 하나가 가진 공격 하나의 진행 상태(발사 간격, 탄, 재장전). 플레이어 무기와 적 공격이 같이 쓴다.
    /// 시간은 Tick으로만 흐른다.
    /// 누구를 맞혔는지(판정)는 호출하는 쪽이 정하고, 이 클래스는 쏠 수 있는지와 피해를 얼마나 줄지만 정한다.
    /// 흐름: <c>if (attack.TryFire()) { /* LastShotSpread로 방향을 흩뜨려 판정 */ attack.ApplyHit(target, distance, zone); }</c>
    /// 탄 퍼짐(Definition.Spread)의 크기도 여기서 진행하고, 그 각도 안에서 실제 방향을 고르는 일은 판정하는 쪽이 한다.
    /// </summary>
    public sealed class Attack
    {
        public Unit Owner { get; }
        public AttackDefinition Definition { get; private set; }

        /// <summary>남은 탄. 탄창 없는 공격이면 늘 0이고 의미 없다.</summary>
        public int Ammo { get; private set; }

        public bool IsReloading { get; private set; }

        /// <summary>
        /// 이번 재장전이 얼마나 진행됐는지, 0~1(#245). 재장전 중이 아니면 0. 배율 1 기준으로 남은 재장전에서 구하므로
        /// ReloadSpeedMultiplier가 크면 그만큼 빨리 오르고, 도중에 배율이 바뀌면 그때부터 오르는 빠르기가 바뀐다.
        /// 1에 닿는 Tick에 재장전이 끝나(IsReloading이 꺼지고 탄창이 찬다) 0으로 돌아간다. 1인칭 재장전 동작을 이 값에 맞춰 튼다.
        /// </summary>
        public float ReloadProgress => IsReloading && Definition.ReloadTime > 0f
            ? Math.Min(Math.Max(1f - reloadRemaining / Definition.ReloadTime, 0f), 1f)
            : 0f;

        /// <summary>다음 발이 쓸 탄 퍼짐, 도(조준선에서 벗어날 수 있는 최대 각도). 퍼짐이 없는 공격이면 늘 0.</summary>
        public float CurrentSpread { get; private set; }

        /// <summary>
        /// 마지막으로 성공한 TryFire가 쓴 탄 퍼짐, 도. 그 발을 쏘기 전의 CurrentSpread다(첫 발은 0).
        /// 판정하는 쪽은 TryFire가 true를 돌려준 직후 이 각도 안에서 방향을 고른다. 아직 쏘지 않았으면 0.
        /// </summary>
        public float LastShotSpread { get; private set; }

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
        /// 재장전 중에 바꾸면 다음 Tick부터 남은 부분에 반영된다(진행 중이던 재장전도 빨라지거나 느려진다).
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

        /// <summary>주인이 살아 있고, 기절하지 않았고, 발사 간격이 지났고, 재장전 중이 아니고, 탄이 있는지(탄을 쓰지 않는 중이면 탄은 보지 않는다).</summary>
        public bool CanFire => CanOwnerAct
                               && cooldownRemaining <= 0f
                               && !IsReloading
                               && (!UsesAmmo || Ammo > 0);

        /// <summary>한 발을 쐈다. 탄과 발사 간격은 이미 쓴 상태다.</summary>
        public event Action<Attack> Fired;

        public event Action<Attack> ReloadStarted;

        /// <summary>재장전이 끝나 탄창이 가득 찼다.</summary>
        public event Action<Attack> Reloaded;

        private bool HasMagazine => Definition.MagazineSize > 0;

        /// <summary>다음 발이 탄을 쓰는지. 탄창이 없거나 탄을 쓰지 않는 중(AmmoFreeCount)이면 false.</summary>
        public bool UsesAmmo => HasMagazine && ammoFreeCount == 0;

        private bool CanOwnerAct => IsOwnerAlive && !Owner.IsStunned;
        private bool IsOwnerAlive => Owner.State == UnitLifeState.Alive && !Owner.IsRemoved;
        private float CurrentFireInterval => Definition.FireInterval / fireRateMultiplier;

        private float damageMultiplier = 1f;
        private float fireRateMultiplier = 1f;
        private float reloadSpeedMultiplier = 1f;
        private int ammoFreeCount;

        // 다음 발사까지 남은 시간. 0 이하이면 쏠 수 있다. 음수는 지난 프레임에서 넘친 시간으로, 다음 발사에 이월된다.
        private float cooldownRemaining;

        // 남은 재장전, 배율 1 기준의 초(ReloadTime에서 시작). Tick에서 줄일 때 그때의 배율을 곱하므로
        // 도중에 배율이 바뀌면 남은 부분에만 반영된다.
        private float reloadRemaining;

        // 마지막 발 뒤 흐른 시간, 초. 퍼짐이 남아 있는 동안만 센다(회복 시작 시점을 정하는 데만 쓴다).
        private float timeSinceLastShot;

        public Attack(Unit owner, AttackDefinition definition)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Ammo = definition.MagazineSize;
            owner.Revived += OnOwnerRevived;
        }

        /// <summary>
        /// 수치를 바꿔 끼운다(플레이 중 수치 조정, #158). 다음 발, 다음 명중, 다음 재장전부터 새 값이다. 진행 상태는 그대로 두되
        /// 새 값에 맞지 않는 것만 맞춘다: 탄은 새 탄창 크기를 넘지 않게(탄창이 새로 생겼으면 가득), 탄창이 없어지면 재장전을 끝내고,
        /// 남은 재장전·남은 발사 간격·탄 퍼짐은 새 값보다 크지 않게 줄인다. 배율(피해, 연사, 재장전 속도)은 건드리지 않는다.
        /// </summary>
        public void SetDefinition(AttackDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            var hadMagazine = HasMagazine;
            Definition = definition;
            Ammo = hadMagazine ? Math.Min(Ammo, definition.MagazineSize) : definition.MagazineSize;
            if (IsReloading && (!HasMagazine || Ammo >= definition.MagazineSize))
            {
                IsReloading = false;
                reloadRemaining = 0f;
            }

            reloadRemaining = Math.Min(reloadRemaining, definition.ReloadTime);
            cooldownRemaining = Math.Min(cooldownRemaining, CurrentFireInterval);
            CurrentSpread = definition.Spread != null ? Math.Min(CurrentSpread, definition.Spread.Max) : 0f;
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

            AdvanceSpreadOnShot();
            Fired?.Invoke(this);
            return true;
        }

        /// <summary>
        /// 재장전을 시작한다. 탄창이 있고, 덜 찼고, 재장전 중이 아니고, 주인이 살아 있고 기절하지 않았을 때만 시작하고 true. 하던 재장전은 기절해도 이어진다.
        /// 남은 재장전은 ReloadTime에서 시작해 Tick마다 그때의 ReloadSpeedMultiplier만큼 빨리 준다.
        /// 그래서 진행 중이던 재장전도 배율이 바뀌면 남은 부분이 빨라지거나 느려진다.
        /// </summary>
        public bool StartReload()
        {
            if (!HasMagazine || Ammo >= Definition.MagazineSize || IsReloading || !CanOwnerAct)
            {
                return false;
            }

            IsReloading = true;
            reloadRemaining = Definition.ReloadTime;
            ReloadStarted?.Invoke(this);
            return true;
        }

        /// <summary>
        /// 복제 유닛의 무기를 권한 쪽에서 받은 탄과 재장전 상태에 맞춘다(#193). 이벤트는 올리지 않는다.
        /// ammo는 0과 탄창 크기 사이로 맞춘다. 탄창이 없으면 아무 일도 하지 않는다. 주인이 복제가 아니면 예외.
        /// </summary>
        public void Restore(int ammo, bool reloading, float reloadProgress)
        {
            RequireReplica();
            if (!HasMagazine)
            {
                return;
            }

            Ammo = Math.Clamp(ammo, 0, Definition.MagazineSize);
            IsReloading = reloading;
            var progress = reloadProgress > 0f ? Math.Min(reloadProgress, 1f) : 0f;
            reloadRemaining = reloading ? Definition.ReloadTime * (1f - progress) : 0f;
        }

        /// <summary>
        /// 다른 PC에서 쏜 한 발을 복제 유닛의 무기에 알린다(#193). 쏠 수 있는지 보지 않고 탄도 쓰지 않으며 Fired만 올린다(표시가 발을 센다).
        /// 주인이 복제가 아니면 예외.
        /// </summary>
        public void EchoShot()
        {
            RequireReplica();
            Fired?.Invoke(this);
        }

        private void RequireReplica()
        {
            if (!Owner.IsReplica)
            {
                throw new InvalidOperationException("받은 값은 복제 유닛의 무기에만 적용할 수 있다.");
            }
        }

        /// <summary>
        /// 시간을 흘려 발사 간격, 재장전, 탄 퍼짐 회복을 진행한다. 0 이하나 NaN은 무시한다.
        /// 재장전과 퍼짐 회복은 주인이 쓰러져도 멈추지 않는다. 주인이 부활하면 재장전을 끝내고 탄창을 가득 채운다.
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

            RecoverSpread(deltaTime);

            if (IsReloading)
            {
                reloadRemaining -= deltaTime * reloadSpeedMultiplier;
                if (reloadRemaining <= 0f)
                {
                    IsReloading = false;
                    reloadRemaining = 0f;
                    Ammo = Definition.MagazineSize;
                    Reloaded?.Invoke(this);
                }
            }
        }

        // 부활하면 탄창이 가득 찬 채로 돌아온다(#257). 쓰러질 때 하던 재장전은 이어가지 않고 끝낸다.
        // 재장전을 마친 것이 아니므로 Reloaded는 올리지 않는다. 탄창이 없는 공격이면 Ammo는 그대로 0이다.
        private void OnOwnerRevived(Unit owner)
        {
            IsReloading = false;
            reloadRemaining = 0f;
            Ammo = Definition.MagazineSize;
        }

        /// <summary>
        /// 몸(HitZone.Body)을 맞힌 것으로 피해를 준다. ApplyHit(target, distance, HitZone.Body)와 같다.
        /// 범위 공격처럼 부위가 없는 공격은 이것을 쓴다. 머리 배율은 부위를 가린 판정만 ApplyHit(…, HitZone.Head)로 받는다.
        /// </summary>
        public AttackHitResult ApplyHit(IDamageable target, float distance)
        {
            return ApplyHit(target, distance, HitZone.Body);
        }

        /// <summary>
        /// 판정 결과를 받아 피해를 준다. 피해 정보는 (실제 피해, NormalAttack, Owner)이다. 실제 피해는 DamageAt 참고.
        /// distance는 주인에서 명중 지점(범위 공격이면 터진 지점)까지의 거리, m. 사거리 검사와 거리별 피해 감소에 쓴다.
        /// zone은 맞은 부위. Head면 Definition.HeadshotMultiplier를 곱한다.
        /// 발사 간격, 탄, 주인의 상태는 보지 않는다. 투척물처럼 쏜 뒤 날아가서 맞는 공격은
        /// 맞는 순간 주인이 쓰러졌거나 다음 발사 간격 중일 수 있기 때문이다. 쏠 수 있는지는 TryFire가 정한다.
        /// </summary>
        public AttackHitResult ApplyHit(IDamageable target, float distance, HitZone zone)
        {
            return ApplyHit(target, distance, zone, Vector3.Zero);
        }

        /// <summary>
        /// 몸을 맞힌 것으로 방향이 있는 피해를 준다. ApplyHit(target, distance, HitZone.Body, direction)와 같다.
        /// </summary>
        public AttackHitResult ApplyHit(IDamageable target, float distance, Vector3 direction)
        {
            return ApplyHit(target, distance, HitZone.Body, direction);
        }

        /// <summary>
        /// ApplyHit(target, distance, zone)에 피해가 맞은 쪽을 미는 방향(DamageInfo.Direction, #267)을 더한다.
        /// direction은 표시(쓰러지는 방향)에만 쓰이고 피해량·판정은 바꾸지 않는다. Vector3.Zero면 방향 없음.
        /// </summary>
        public AttackHitResult ApplyHit(IDamageable target, float distance, HitZone zone, Vector3 direction)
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

            target.TakeDamage(new DamageInfo(DamageAt(zone, distance), DamageKind.NormalAttack, Owner, direction));
            return AttackHitResult.Applied;
        }

        /// <summary>
        /// ApplyHit이 실제로 줄 피해. Damage × DamageMultiplier × 부위 배율 × 거리 배율을 모두 곱한 뒤 한 번만 반올림한다(.5는 올림). 1보다 작으면 1.
        /// 배율마다 반올림하면 곱하는 순서에 따라 값이 달라지고(15 × 1.3 = 19.5 → 20, × 1.5 = 30 이지만 한 번에 하면 29.25 → 29) 오차가 쌓인다.
        /// 배율이 곱해진 피해의 반올림 규칙은 여기 한 곳에만 둔다.
        /// </summary>
        public int DamageAt(HitZone zone, float distance)
        {
            var zoneMultiplier = zone == HitZone.Head ? Definition.HeadshotMultiplier : 1f;
            var falloffMultiplier = Definition.Falloff != null ? Definition.Falloff.MultiplierAt(distance) : 1f;

            // 아주 큰 배율은 먼저 double로 걸러낸다. 배율은 유한한 양수면 다 받으므로(1e30 등) 그대로 decimal로 바꾸면
            // 약 7.9e28을 넘을 때 OverflowException이 난다. 부위 배율은 0.0001~100, 거리 배율은 0.0001~1이고 Damage는 1 이상이라,
            // 곱이 int.MaxValue보다 작으면 각 배율도 decimal 범위 안이다.
            if ((double)Definition.Damage * damageMultiplier * zoneMultiplier * falloffMultiplier >= int.MaxValue)
            {
                return int.MaxValue;
            }

            // float 배율은 1.3f가 1.29999995이고 곱하고 나누며 오차가 더 붙는다. double로 곱하면 15 × 1.3이 19.4999…가 되고,
            // 소수 자리에서 반올림한 double도 0.29처럼 십진수로 정확히 나타낼 수 없어 50 × 0.29가 14.4999…가 된다.
            // 그래서 decimal로 계산한다. (decimal)float는 유효숫자 7자리로 바꾸므로 1.29999995f가 정확히 1.3이 되고,
            // 기획 배율은 소수 넷째 자리까지라 넷째 자리 반올림이 곱하고 나누며 쌓인 오차를 없앤다. 그러면 .5가 정확히 .5다.
            // 배율 하나하나를 넷째 자리로 반올림한 뒤 decimal로 정확히 곱한다. 곱한 배율을 다시 넷째 자리로 자르지 않는다
            // (1.3 × 0.75 = 0.975처럼 자릿수가 늘어도 그대로 둬야 15 × 1.3 × 0.75 = 14.625가 정확히 나온다).
            // 거리 배율은 계산한 float라(48m에서 0.69999…) 이 반올림으로 기획 값(0.7)에 맞춰진다.
            var multiplier = Math.Round((decimal)damageMultiplier, 4)
                             * Math.Round((decimal)zoneMultiplier, 4)
                             * Math.Round((decimal)falloffMultiplier, 4);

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

        // 쏜 발은 쏘기 전의 퍼짐을 쓰고(첫 발 0도), 그 뒤에 한 발만큼 커진다.
        private void AdvanceSpreadOnShot()
        {
            LastShotSpread = CurrentSpread;
            var spread = Definition.Spread;
            if (spread == null)
            {
                return;
            }

            CurrentSpread = Math.Min(spread.Max, CurrentSpread + spread.PerShot);
            timeSinceLastShot = 0f;
        }

        // 마지막 발에서 RecoveryDelay가 지난 시간만큼만 줄인다. 한 Tick이 그 경계에 걸쳐도 넘은 부분만 회복에 쓴다.
        private void RecoverSpread(float deltaTime)
        {
            var spread = Definition.Spread;
            if (spread == null || CurrentSpread <= 0f)
            {
                return;
            }

            var before = timeSinceLastShot;
            timeSinceLastShot += deltaTime;
            var recovering = timeSinceLastShot - Math.Max(before, spread.RecoveryDelay);
            if (recovering > 0f)
            {
                CurrentSpread = Math.Max(0f, CurrentSpread - spread.RecoveryRate * recovering);
            }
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
