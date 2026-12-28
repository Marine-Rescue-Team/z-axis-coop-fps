namespace Game.Core
{
    /// <summary>
    /// 한 발에 하나만 맞히는 보스 공격(즉시 명중 총탄, 트리 맨의 전구, #198)이 멈춰 맞히는 것.
    /// 기획서: 공격 대상은 플레이어뿐이고, 파괴 가능한 상자는 엄폐물이라 보스의 공격에 부서진다.
    /// 그래서 맞히는 것은 주인과 다른 편의 살아 있는 유닛(플레이어)과 부서지지 않은 상자(Destructible)뿐이다.
    /// 같은 편 유닛(다른 적)과 거점은 맞히지 않고 지나간다. 쓰러졌거나 제거된 유닛도 지나간다.
    /// 무적인 플레이어는 몸이 있으므로 멈추되 피해는 받지 않는다(Attack.ApplyHit가 거른다).
    /// </summary>
    public static class SingleHitRule
    {
        public static bool Stops(Team ownerTeam, IDamageable candidate)
        {
            switch (candidate)
            {
                case Destructible crate:
                    return !crate.IsBroken;
                case Unit unit:
                    return unit.Team != ownerTeam && unit.State == UnitLifeState.Alive && !unit.IsRemoved;
                default:
                    return false;
            }
        }
    }
}
