namespace Game.Core
{
    /// <summary>권한 쪽이 무기 동작(WeaponReport) 하나를 처리한 결과. TooFast부터는 거절이라 쏘지 않은 것으로 친다.</summary>
    public enum WeaponOutcome
    {
        /// <summary>받아들였다. 피해를 줄 대상은 없다(빗나감, 벽, 이미 없어진 대상, 재장전 시작).</summary>
        Accepted,

        /// <summary>받아들였고 피해를 줬다.</summary>
        Damaged,

        /// <summary>받아들였지만 대상이 피해를 받을 수 없다(쓰러짐, 빠짐, 부서짐, 무적).</summary>
        TargetCannotBeDamaged,

        /// <summary>받아들였지만 같은 편이다.</summary>
        SameTeam,

        /// <summary>받아들였지만 권한 쪽이 아는 위치로 사거리 밖이다.</summary>
        OutOfRange,

        /// <summary>거절: 처리하는 속도보다 보고가 많이 쌓였다(무기의 연사 속도보다 빨리 쐈다).</summary>
        TooFast,

        /// <summary>거절: 탄이 없다.</summary>
        NoAmmo,

        /// <summary>거절: 쓰러졌거나 판이 진행 중이 아니다.</summary>
        CannotAct,

        /// <summary>거절: 재장전할 수 없다(이미 가득 찼거나 재장전 중).</summary>
        CannotReload,

        /// <summary>거절: 값이 잘못됐다(NaN, 무한대, 없는 동작).</summary>
        Invalid,
    }

    /// <summary>
    /// 권한 쪽 무기의 탄과 재장전 상태를 값으로 꺼낸 것(#193, PlayerWeapon.CaptureState). 네트워크 직렬화를 위해 필드로 둔다.
    /// </summary>
    public readonly struct WeaponState
    {
        /// <summary>몇 번 동작까지 반영된 값인지(WeaponReport.Number). 이보다 큰 번호는 아직 처리하지 않았다. 받은 보고가 없으면 0.</summary>
        public readonly int SettledNumber;

        public readonly int Ammo;
        public readonly bool IsReloading;

        /// <summary>재장전 진행, 0~1(Attack.ReloadProgress).</summary>
        public readonly float ReloadProgress;

        public WeaponState(int settledNumber, int ammo, bool isReloading = false, float reloadProgress = 0f)
        {
            SettledNumber = settledNumber;
            Ammo = ammo;
            IsReloading = isReloading;
            ReloadProgress = reloadProgress;
        }
    }

    /// <summary>
    /// 무기 동작 하나의 결과와 그 직후의 무기 상태(#193). 권한 쪽이 모든 PC에 보낸다: 쏜 사람은 결과 표시와 탄 보정에 쓰고,
    /// 나머지는 사격·재장전 표시에 쓴다(PlayerWeapon.ApplyVerdict). 네트워크 직렬화를 위해 필드로 둔다.
    /// </summary>
    public readonly struct WeaponVerdict
    {
        public readonly WeaponReport Report;
        public readonly WeaponOutcome Outcome;

        /// <summary>준 피해. Damaged가 아니면 0. 남은 체력보다 커도 줄이지 않은 값이다.</summary>
        public readonly int Damage;

        /// <summary>이 발이 대상을 쓰러뜨리거나 부쉈는지.</summary>
        public readonly bool Killed;

        public readonly WeaponState State;

        public bool IsRejected => Outcome >= WeaponOutcome.TooFast;

        public WeaponVerdict(WeaponReport report, WeaponOutcome outcome, int damage, bool killed, WeaponState state)
        {
            Report = report;
            Outcome = outcome;
            Damage = damage;
            Killed = killed;
            State = state;
        }
    }
}
