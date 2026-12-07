namespace Game.Core
{
    /// <summary>
    /// 명중 부위. 부위에 따른 배율은 무기 데이터(AttackDefinition.HeadshotMultiplier)가 정한다.
    /// 부위를 가리는 것은 판정하는 쪽의 몫이다. 범위 공격처럼 부위가 없는 공격은 늘 Body로 친다.
    /// </summary>
    public enum HitZone
    {
        /// <summary>몸. 배율 없음. 부위를 모르거나 없으면 이것이다.</summary>
        Body,

        /// <summary>머리. HeadshotMultiplier를 곱한다.</summary>
        Head,
    }
}
