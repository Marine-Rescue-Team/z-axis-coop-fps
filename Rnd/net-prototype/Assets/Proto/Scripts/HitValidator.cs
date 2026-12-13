namespace Proto
{
    public enum HitResult : byte
    {
        Accepted,
        NoTarget,      // 대상이 없음 (이미 제거됨, 잘못된 id)
        TargetDead,    // 대상이 피해를 받을 수 없음
        ShooterDead,   // 쏜 사람이 쓰러져 있음
        FireRate,      // 발사 간격보다 빠름
        OutOfRange,    // 사거리 + 여유값 밖
        UnknownWeapon,
    }

    /// <summary>무기 데이터. 피해량은 서버만 이 표에서 읽는다. 클라이언트는 무기 id만 보낸다.</summary>
    public readonly struct WeaponSpec
    {
        public readonly int Damage;
        public readonly float FireInterval;
        public readonly float Range;

        public WeaponSpec(int damage, float fireInterval, float range)
        {
            Damage = damage;
            FireInterval = fireInterval;
            Range = range;
        }

        public static bool TryGet(byte id, out WeaponSpec spec)
        {
            switch (id)
            {
                case 0: spec = new WeaponSpec(10, 0.1f, 60f); return true;   // 돌격소총
                case 1: spec = new WeaponSpec(80, 1.2f, 150f); return true;  // 저격총
                default: spec = default; return false;
            }
        }
    }

    /// <summary>
    /// 클라이언트 명중 보고를 서버가 받아들일지 정한다. 엔진에 의존하지 않아 EditMode 테스트로 검증한다.
    /// 목적은 치트 방지보다 클라이언트 버그가 서버 상태를 깨지 않게 하는 것.
    /// </summary>
    public static class HitValidator
    {
        /// <summary>클라이언트가 보는 적은 보간 때문에 약 100ms 늦다. 그만큼 사거리에 여유를 둔다.</summary>
        public const float RangeMargin = 3f;

        /// <summary>네트워크 지터로 요청이 몰려 도착하는 것을 허용하는 비율.</summary>
        public const float FireIntervalTolerance = 0.75f;

        public static HitResult Validate(
            bool weaponKnown, WeaponSpec weapon,
            bool shooterAlive,
            bool targetExists, bool targetCanBeDamaged,
            double now, double lastAcceptedFireTime,
            float distance)
        {
            if (!weaponKnown) return HitResult.UnknownWeapon;
            if (!shooterAlive) return HitResult.ShooterDead;
            if (!targetExists) return HitResult.NoTarget;
            if (!targetCanBeDamaged) return HitResult.TargetDead;
            if (now - lastAcceptedFireTime < weapon.FireInterval * FireIntervalTolerance) return HitResult.FireRate;
            if (distance > weapon.Range + RangeMargin) return HitResult.OutOfRange;
            return HitResult.Accepted;
        }
    }
}
