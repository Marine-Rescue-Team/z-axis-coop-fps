namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(PlayerWeaponFeedback, PlayerCrosshair)가 보는 무기 상태(network-boundary.md 3.6의 A안). 지금은 코어 Attack을 감싼
    /// CoreWeaponView가 채운다(PlayerWeapon.View). 한 발의 결과(PlayerWeapon.Shot)는 코어 객체가 아니라 그대로 쓴다.
    /// </summary>
    public interface IWeaponView
    {
        bool IsReloading { get; }

        /// <summary>다음 발의 탄 퍼짐, 도.</summary>
        float CurrentSpread { get; }
    }
}
