using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>한 라운드의 길이, 입구 수와 웨이브 구성.</summary>
    public sealed class RoundWaveDefinition
    {
        public float Duration { get; }
        public int EntranceCount { get; }

        /// <summary>시작 시각이 빠른 순서. 같은 시각이면 입력 순서.</summary>
        public IReadOnlyList<WaveDefinition> Waves { get; }

        public RoundWaveDefinition(float duration, int entranceCount, IReadOnlyList<WaveDefinition> waves)
        {
            if (!(duration > 0f) || float.IsInfinity(duration))
            {
                throw new ArgumentOutOfRangeException(nameof(duration));
            }

            if (entranceCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(entranceCount));
            }

            var copy = waves?.ToArray();
            if (copy == null || Array.Exists(copy, wave => wave == null))
            {
                throw new ArgumentOutOfRangeException(nameof(waves));
            }

            Duration = duration;
            EntranceCount = entranceCount;
            Waves = Array.AsReadOnly(copy.OrderBy(wave => wave.StartTime).ToArray());
        }
    }
}
