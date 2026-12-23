namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(PlayerWeaponFeedback, PlayerCrosshair)가 보는 무기 상태(network-boundary.md 3.6의 A안). 지금은 코어 Attack을 감싼
    /// CoreWeaponView가 채운다(PlayerWeapon.View). 한 발의 결과(PlayerWeapon.Shot)는 코어 객체가 아니라 그대로 쓴다.
    /// </summary>
    public interface IWeaponView
    {
        bool IsReloading { get; }

        /// <summary>이번 재장전의 진행, 0~1(Attack.ReloadProgress). 재장전 중이 아니면 0. 1인칭 재장전 동작(FirstPersonAnimationDriver)이 이 값을 따라간다.</summary>
        float ReloadProgress { get; }

        /// <summary>다음 발의 탄 퍼짐, 도.</summary>
        float CurrentSpread { get; }

        /// <summary>
        /// 이 뷰가 생긴 뒤 쏜 발 수. 쏠 때마다 1씩 는다. 표시(CharacterAnimationDriver)가 값이 바뀌는 것을 보고 쏘는 동작을 켠다.
        /// 뷰가 바뀌면(새 Attack) 0부터 다시 센다.
        /// </summary>
        int ShotCount { get; }
    }
}
