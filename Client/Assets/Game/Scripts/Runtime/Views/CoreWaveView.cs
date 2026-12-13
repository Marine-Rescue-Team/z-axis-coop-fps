using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>코어 WaveRunner로 채우는 IWaveView. 값은 읽을 때마다 WaveRunner에서 읽는다.</summary>
    public sealed class CoreWaveView : IWaveView
    {
        private readonly WaveRunner runner;

        public CoreWaveView(WaveRunner runner)
        {
            this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
        }

        public int CurrentWave => runner.CurrentWave;

        public int WaveCount => runner.WaveCount;

        public int Cycle => runner.Cycle;
    }
}
