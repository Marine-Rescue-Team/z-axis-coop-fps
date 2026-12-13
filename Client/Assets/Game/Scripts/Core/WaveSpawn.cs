namespace Game.Core
{
    /// <summary>한 마리의 적을 생성할 라운드 기준 시각과 입구.</summary>
    public readonly struct WaveSpawn
    {
        public float Time => (float)ScheduledTime;
        public int WaveIndex { get; }
        public string EnemyId { get; }
        public int Entrance { get; }

        // float 범위를 넘는 시각도 검증과 실행에서 쓸 수 있도록 보관한다.
        internal double ScheduledTime { get; }

        public WaveSpawn(float time, int waveIndex, string enemyId, int entrance)
            : this((double)time, waveIndex, enemyId, entrance)
        {
        }

        internal WaveSpawn(double time, int waveIndex, string enemyId, int entrance)
        {
            ScheduledTime = time;
            WaveIndex = waveIndex;
            EnemyId = enemyId;
            Entrance = entrance;
        }
    }
}
