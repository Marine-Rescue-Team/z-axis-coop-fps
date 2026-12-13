namespace Game.Core
{
    /// <summary>
    /// 피해를 준 수단의 종류. 궁극기 피해는 Skill에 속한다.
    /// 궁극기 게이지는 피해 중에서는 NormalAttack 피해로만 찬다(시간에 따른 자동 충전은 따로 찬다).
    /// </summary>
    public enum DamageKind
    {
        /// <summary>일반 공격. 무기 사격, 근접 같은 기본 공격.</summary>
        NormalAttack,

        /// <summary>스킬. 스킬과 궁극기.</summary>
        Skill,

        /// <summary>지형 장치. 고드름 천장 등 장치가 주는 피해.</summary>
        TerrainDevice,
    }
}
