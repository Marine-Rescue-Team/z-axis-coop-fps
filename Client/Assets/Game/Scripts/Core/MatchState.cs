namespace Game.Core
{
    /// <summary>한 판의 진행 상태. Waiting → InProgress → Won 또는 Lost 순서로만 바뀐다.</summary>
    public enum MatchState
    {
        /// <summary>만들어졌고 아직 시작하지 않았다. 이때만 플레이어를 넣을 수 있다.</summary>
        Waiting,

        /// <summary>진행 중. 승패 판정과 자동 부활이 돈다.</summary>
        InProgress,

        /// <summary>승리로 끝났다. 더 바뀌지 않는다.</summary>
        Won,

        /// <summary>패배로 끝났다. 더 바뀌지 않는다.</summary>
        Lost,
    }
}
