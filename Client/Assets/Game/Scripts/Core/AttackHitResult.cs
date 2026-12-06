namespace Game.Core
{
    /// <summary>Attack.ApplyHit의 결과. Applied가 아니면 피해를 주지 않았다.</summary>
    public enum AttackHitResult
    {
        /// <summary>피해를 줬다.</summary>
        Applied,

        /// <summary>대상이 지금 피해를 받을 수 없다(쓰러짐, 제거됨, 파괴됨, 부활 직후 무적).</summary>
        TargetCannotBeDamaged,

        /// <summary>대상이 공격한 유닛과 같은 편이다.</summary>
        SameTeam,

        /// <summary>명중 거리가 사거리보다 멀다.</summary>
        OutOfRange,
    }
}
