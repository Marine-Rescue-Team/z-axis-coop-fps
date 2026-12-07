using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>한 웨이브의 라운드 기준 시작 시각과, 입력 순서대로 보관한 생성 항목.</summary>
    public sealed class WaveDefinition
    {
        public float StartTime { get; }
        public IReadOnlyList<WaveSpawnEntry> Entries { get; }

        public WaveDefinition(float startTime, IReadOnlyList<WaveSpawnEntry> entries)
        {
            if (!(startTime >= 0f) || float.IsInfinity(startTime))
            {
                throw new ArgumentOutOfRangeException(nameof(startTime));
            }

            var copy = entries?.ToArray();
            if (copy == null || Array.Exists(copy, entry => entry == null))
            {
                throw new ArgumentOutOfRangeException(nameof(entries));
            }

            StartTime = startTime;
            Entries = Array.AsReadOnly(copy);
        }
    }
}
