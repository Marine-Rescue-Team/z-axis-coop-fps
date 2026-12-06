using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>라운드 시간에 맞춰 웨이브 시작과 적 생성 요청을 올린다.</summary>
    public sealed class WaveRunner
    {
        private readonly RoundWaveDefinition round;
        private readonly List<WaveSpawn> schedule;
        private double elapsedSeconds;
        private bool ticking;
        private bool finishedNotified;

        public float Elapsed => (float)elapsedSeconds;
        public float Duration => round.Duration;
        public int WaveCount => round.Waves.Count;

        /// <summary>마지막으로 시작한 웨이브 번호. 첫 웨이브 전이면 0.</summary>
        public int CurrentWave { get; private set; }

        public int TotalSpawnCount => schedule.Count;
        public int SpawnedCount { get; private set; }
        public bool IsFinished => SpawnedCount == TotalSpawnCount;

        /// <summary>웨이브 시작 시각에 불린다. 인자는 0부터인 웨이브 인덱스.</summary>
        public event Action<WaveRunner, int> WaveStarted;
        public event Action<WaveRunner, WaveSpawn> SpawnRequested;
        public event Action<WaveRunner> Finished;

        public WaveRunner(RoundWaveDefinition round)
        {
            this.round = round ?? throw new ArgumentNullException(nameof(round));
            schedule = WaveSchedule.Build(round);
        }

        public void Tick(float deltaTime)
        {
            if (ticking || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            ticking = true;
            try
            {
                // 작은 시간도 잃지 않도록 누적은 double로 한다.
                elapsedSeconds += deltaTime;
                var elapsed = Elapsed;
                var dueTime = float.IsInfinity(elapsed) ? elapsedSeconds : elapsed;
                if (TotalSpawnCount == 0)
                {
                    NotifyFinished();
                }

                while (true)
                {
                    var spawn = IsFinished ? default : schedule[SpawnedCount];
                    var spawnDue = !IsFinished && spawn.ScheduledTime <= dueTime;
                    if (StartsBeforeSpawn(dueTime, spawnDue, spawn))
                    {
                        var waveIndex = CurrentWave++;
                        WaveStarted?.Invoke(this, waveIndex);
                        continue;
                    }

                    if (!spawnDue)
                    {
                        break;
                    }

                    RequestSpawn(spawn);
                }
            }
            finally
            {
                ticking = false;
            }
        }

        private bool StartsBeforeSpawn(double dueTime, bool spawnDue, WaveSpawn spawn)
        {
            if (CurrentWave == WaveCount)
            {
                return false;
            }

            var startTime = round.Waves[CurrentWave].StartTime;
            return startTime <= dueTime && (!spawnDue || startTime < spawn.ScheduledTime
                || (startTime == spawn.ScheduledTime && CurrentWave <= spawn.WaveIndex));
        }

        private void RequestSpawn(WaveSpawn spawn)
        {
            // 듣는 쪽이 예외를 던져도 같은 생성 요청을 다시 올리지 않는다.
            SpawnedCount++;
            if (!IsFinished)
            {
                SpawnRequested?.Invoke(this, spawn);
                return;
            }

            Exception firstException = null;
            try
            {
                SpawnRequested?.Invoke(this, spawn);
            }
            catch (Exception exception)
            {
                firstException = exception;
                throw;
            }
            finally
            {
                try
                {
                    NotifyFinished();
                }
                catch (Exception) when (firstException != null)
                {
                    // 마지막 생성 요청과 완료 알림이 모두 예외를 던지면 첫 예외를 보낸다.
                }
            }
        }

        private void NotifyFinished()
        {
            if (finishedNotified)
            {
                return;
            }

            finishedNotified = true;
            Finished?.Invoke(this);
        }
    }
}
