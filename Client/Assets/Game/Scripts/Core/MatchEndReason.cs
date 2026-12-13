namespace Game.Core
{
    /// <summary>한 판이 끝난 이유. 끝나지 않았으면 None.</summary>
    public enum MatchEndReason
    {
        None,

        /// <summary>거점(창고 문) 체력이 0이 됐다.</summary>
        BaseDestroyed,

        /// <summary>2명 이상일 때 접속한 플레이어 전원이 동시에 쓰러졌다.</summary>
        AllPlayersDowned,

        /// <summary>승리 조건을 채웠다.</summary>
        Victory,
    }
}
