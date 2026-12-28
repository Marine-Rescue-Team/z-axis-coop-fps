using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>코어 RoundFlow로 채우는 IRoundView. 값은 읽을 때마다 RoundFlow에서 읽는다.</summary>
    public sealed class CoreRoundView : IRoundView
    {
        private readonly RoundFlow flow;

        public CoreRoundView(RoundFlow flow)
        {
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        public int Round => flow.Round;

        public int RoundCount => flow.RoundCount;

        public RoundSection Section => flow.Section;

        // 라운드마다 새 WaveRunner가 일반 구간과 함께 시작하고 일반 구간 동안만 흐르므로, 그 누적 시간이 일반 구간의 경과 시간이다.
        public float NormalElapsed => flow.Section == RoundSection.Normal ? flow.Waves.TotalElapsed : 0f;
    }
}
