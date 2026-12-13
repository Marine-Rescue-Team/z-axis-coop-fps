using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>한 라운드의 계획: 일반 구간의 웨이브 구성과, 보스 구간에 내보낼 보스 목록.</summary>
    public sealed class RoundPlan
    {
        public RoundWaveDefinition Waves { get; }

        /// <summary>보스 구간에 내보낼 보스. 입력 순서대로 내보낸다. 비어 있을 수 있다.</summary>
        public IReadOnlyList<BossSpawn> Bosses { get; }

        public RoundPlan(RoundWaveDefinition waves, IReadOnlyList<BossSpawn> bosses)
        {
            Waves = waves ?? throw new ArgumentNullException(nameof(waves));
            Bosses = Array.AsReadOnly((bosses ?? throw new ArgumentNullException(nameof(bosses))).ToArray());
        }
    }
}
