namespace Game.Core
{
    /// <summary>막는 것을 비켜 가는 쪽. 왼쪽과 오른쪽의 좌표 정의는 <see cref="BlockSteering"/>에 있다.</summary>
    public enum BlockSide
    {
        None = 0,
        Left = 1,
        Right = 2,
    }

    /// <summary>
    /// 몸으로 막기 조향이 프레임 사이에 기억하는 상태. 유닛마다 하나씩 들고 매 스텝 결과로 바꿔 끼운다.
    /// default는 "고른 쪽 없음"이다.
    /// </summary>
    public readonly struct BlockSteeringState
    {
        public static BlockSteeringState None => default;

        /// <summary>지금 고른 쪽. 없으면 <see cref="BlockSide.None"/>.</summary>
        public BlockSide Side { get; }

        /// <summary>고른 쪽을 더 유지하는 시간(초). 0 이하면 다음에 막히면 다시 고른다.</summary>
        public float HoldRemaining { get; }

        /// <summary>
        /// 이번 유지 시간 동안 벽 힌트 때문에 쪽을 이미 바꿨는지. 그렇다면 유지 시간이 끝날 때까지 힌트로 다시 바꾸지 않는다.
        /// </summary>
        public bool HintSwitched { get; }

        public BlockSteeringState(BlockSide side, float holdRemaining, bool hintSwitched = false)
        {
            Side = side;
            HoldRemaining = holdRemaining;
            HintSwitched = hintSwitched;
        }
    }
}
