namespace Game.Core
{
    /// <summary>GateAttackerBrain.Tick 한 번의 결정. 기본값은 "멈춰 있음, 공격 안 함"이다.</summary>
    public readonly struct GateAttackerDecision
    {
        /// <summary>거점이 사거리 밖이라 거점 쪽으로 움직여야 한다.</summary>
        public bool ShouldMove { get; }

        /// <summary>이번 Tick에 한 번 공격했다(Attack.TryFire 성공 뒤 ApplyHit으로 피해가 들어감).</summary>
        public bool Attacked { get; }

        public GateAttackerDecision(bool shouldMove, bool attacked)
        {
            ShouldMove = shouldMove;
            Attacked = attacked;
        }
    }
}
