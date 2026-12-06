using System;

namespace Game.Core
{
    /// <summary>한 웨이브에서 같은 종류의 적을 일정 간격으로 생성하는 항목.</summary>
    public sealed class WaveSpawnEntry
    {
        /// <summary>항목의 첫 번째 적부터 입구 0, 1, 2 순으로 돌며 쓴다.</summary>
        public const int AllEntrances = -1;

        public string EnemyId { get; }
        public int Entrance { get; }
        public int Count { get; }
        public float Interval { get; }
        public float StartDelay { get; }

        public WaveSpawnEntry(string enemyId, int entrance, int count, float interval, float startDelay)
        {
            if (string.IsNullOrWhiteSpace(enemyId))
            {
                throw new ArgumentOutOfRangeException(nameof(enemyId));
            }

            if (entrance < AllEntrances)
            {
                throw new ArgumentOutOfRangeException(nameof(entrance));
            }

            if (count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (!(interval >= 0f) || float.IsInfinity(interval))
            {
                throw new ArgumentOutOfRangeException(nameof(interval));
            }

            if (!(startDelay >= 0f) || float.IsInfinity(startDelay))
            {
                throw new ArgumentOutOfRangeException(nameof(startDelay));
            }

            EnemyId = enemyId;
            Entrance = entrance;
            Count = count;
            Interval = interval;
            StartDelay = startDelay;
        }
    }
}
