using System;

namespace Game.Core
{
    /// <summary>보스 구간이 시작될 때 내보낼 보스 한 명의 적 종류 ID와 입구.</summary>
    public readonly struct BossSpawn
    {
        public string EnemyId { get; }

        /// <summary>입구 번호(0부터).</summary>
        public int Entrance { get; }

        public BossSpawn(string enemyId, int entrance)
        {
            if (string.IsNullOrWhiteSpace(enemyId))
            {
                throw new ArgumentOutOfRangeException(nameof(enemyId));
            }

            if (entrance < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(entrance));
            }

            EnemyId = enemyId;
            Entrance = entrance;
        }
    }
}
