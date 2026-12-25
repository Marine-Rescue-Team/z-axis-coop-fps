using System;

namespace Game.Core
{
    /// <summary>보스 구간이 시작될 때 내보낼 보스 한 명의 적 종류 ID와 입구, 처치하면 승리하는 보스인지.</summary>
    public readonly struct BossSpawn
    {
        public string EnemyId { get; }

        /// <summary>입구 번호(0부터).</summary>
        public int Entrance { get; }

        /// <summary>
        /// 최종전에서 이 보스를 처치하면 다른 보스가 남아 있어도 승리한다(기획서의 가짜 산타). 최종전이 아닌 라운드에서는 뜻이 없다.
        /// </summary>
        public bool WinsMatchOnDefeat { get; }

        public BossSpawn(string enemyId, int entrance, bool winsMatchOnDefeat = false)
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
            WinsMatchOnDefeat = winsMatchOnDefeat;
        }
    }
}
