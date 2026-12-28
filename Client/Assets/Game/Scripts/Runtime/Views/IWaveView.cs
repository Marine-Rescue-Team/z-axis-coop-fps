namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(HUD)가 보는 웨이브 진행(network-boundary.md 3.6의 A안). 지금은 코어 WaveRunner를 감싼 CoreWaveView가 채운다
    /// (MatchViews.Waves). 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다.
    /// </summary>
    public interface IWaveView
    {
        /// <summary>마지막으로 시작한 웨이브 번호(1부터). 지금 회차의 첫 웨이브 전이면 0.</summary>
        int CurrentWave { get; }

        int WaveCount { get; }

        /// <summary>반복 회차. 처음 회차는 0.</summary>
        int Cycle { get; }
    }
}
