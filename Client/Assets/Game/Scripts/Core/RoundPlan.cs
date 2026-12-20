using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>한 라운드의 계획: 일반 구간의 웨이브 구성, 보스 구간에 내보낼 보스 목록과 보스 구간에 함께 나올 일반 적의 웨이브 구성.</summary>
    public sealed class RoundPlan
    {
        public RoundWaveDefinition Waves { get; }

        /// <summary>보스 구간에 내보낼 보스. 입력 순서대로 내보낸다. 비어 있을 수 있다.</summary>
        public IReadOnlyList<BossSpawn> Bosses { get; }

        /// <summary>
        /// 보스 구간에 함께 나올 일반 적의 웨이브 구성(#254). 시각은 보스 구간이 시작된 때부터 잰다.
        /// null이거나 웨이브가 없으면 보스 구간에는 보스만 나온다(HasBossWaves가 false).
        /// </summary>
        public RoundWaveDefinition BossWaves { get; }

        /// <summary>보스 구간에 함께 나올 일반 적이 있다(BossWaves에 웨이브가 하나 이상 있다).</summary>
        public bool HasBossWaves => BossWaves != null && BossWaves.Waves.Count > 0;

        /// <param name="bossWaves">보스 구간의 일반 적 구성. 생략하거나 null이면 보스 구간에는 보스만 나온다.</param>
        public RoundPlan(RoundWaveDefinition waves, IReadOnlyList<BossSpawn> bosses, RoundWaveDefinition bossWaves = null)
        {
            Waves = waves ?? throw new ArgumentNullException(nameof(waves));
            Bosses = Array.AsReadOnly((bosses ?? throw new ArgumentNullException(nameof(bosses))).ToArray());
            BossWaves = bossWaves;
        }
    }
}
