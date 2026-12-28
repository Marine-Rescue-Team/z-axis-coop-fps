using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>라운드 시간에 맞춰 웨이브 시작과 적 생성 요청을 올린다.</summary>
    public sealed class WaveRunner
    {
        private readonly RoundWaveDefinition round;
        private readonly List<WaveSpawn> schedule;
        private readonly double cycleLength;
        private double elapsedSeconds;
        private double totalSeconds;
        private bool ticking;
        private bool finishedNotified;

        /// <summary>지금 회차가 시작된 뒤 흐른 시간. 반복하지 않으면 라운드 시작부터 흐른 시간과 같다.</summary>
        public float Elapsed => (float)elapsedSeconds;

        /// <summary>반복한 회차까지 모두 더한, 라운드 시작부터 흐른 시간.</summary>
        public float TotalElapsed => (float)totalSeconds;

        public float Duration => round.Duration;
        public int WaveCount => round.Waves.Count;

        /// <summary>마지막으로 시작한 웨이브 번호. 첫 웨이브 전이면 0.</summary>
        public int CurrentWave { get; private set; }

        public int TotalSpawnCount => schedule.Count;
        public int SpawnedCount { get; private set; }

        /// <summary>
        /// 켜면 한 회차의 모든 웨이브 시작과 생성 요청이 끝나는 순간 일정을 처음부터 다시 돈다.
        /// 다음 회차의 시각은 마지막 웨이브 시작 또는 생성 요청 시각부터 잰다. 기본은 꺼짐.
        /// 회차 중간에 끄면 지금 회차를 끝으로 멈춘다.
        /// </summary>
        public bool Repeat { get; set; }

        /// <summary>지금 도는 회차 번호. 처음 회차는 0이고, 처음부터 다시 돌 때마다 1씩 는다.</summary>
        public int Cycle { get; private set; }

        /// <summary>
        /// 지금 회차의 모든 웨이브가 시작되었고 모든 생성 요청을 내보냈으며, 회차의 끝 시각이 지났다.
        /// 끝 시각은 마지막 웨이브 시작 또는 생성 요청 시각이고, 만들 때 더 늦은 끝 시각을 받았으면 그 시각이다.
        /// </summary>
        public bool IsFinished => CurrentWave == WaveCount && SpawnedCount == TotalSpawnCount && GetDueTime() >= cycleLength;

        /// <summary>웨이브 시작 시각에 불린다. 인자는 0부터인 웨이브 인덱스.</summary>
        public event Action<WaveRunner, int> WaveStarted;
        public event Action<WaveRunner, WaveSpawn> SpawnRequested;

        /// <summary>
        /// 모든 웨이브 시작과 생성 요청이 끝나면 불린다. 반복하지 않으면 한 번, 반복하면 회차마다 한 번 불린다.
        /// 다음 회차로 넘어가기 전에 불리므로 Elapsed는 끝난 회차의 시간이다.
        /// </summary>
        public event Action<WaveRunner> Finished;

        /// <summary>일정을 처음부터 다시 돌기 시작한 직후 불린다. 인자는 새 회차 번호(Cycle).</summary>
        public event Action<WaveRunner, int> Repeated;

        public WaveRunner(RoundWaveDefinition round)
            : this(round, 0d)
        {
        }

        /// <param name="minimumEndTime">
        /// 회차의 끝 시각을 이보다 이르게 잡지 않는다. 인원별 보정(#197)으로 줄인 구성표를 보정 전 구성표의 끝 시각에 끝내려고 쓴다.
        /// </param>
        internal WaveRunner(RoundWaveDefinition round, double minimumEndTime)
        {
            this.round = round ?? throw new ArgumentNullException(nameof(round));
            schedule = WaveSchedule.Build(round);
            cycleLength = Math.Max(GetCycleLength(this.round, schedule), minimumEndTime);
        }

        /// <summary>구성표의 끝 시각: 마지막 웨이브 시작 또는 생성 시각.</summary>
        internal static double GetEndTime(RoundWaveDefinition round)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            return GetCycleLength(round, WaveSchedule.Build(round));
        }

        public void Tick(float deltaTime)
        {
            if (ticking || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            ticking = true;
            Exception firstException = null;
            try
            {
                // 작은 시간도 잃지 않도록 누적은 double로 한다.
                elapsedSeconds += deltaTime;
                totalSeconds += deltaTime;

                // 한 번의 Tick에서는 많아야 한 번만 처음부터 다시 돈다. 회차 길이가 0이거나 deltaTime이
                // 아주 커도 일이 끝없이 늘지 않는다. 다 쓰지 못한 시간은 Elapsed에 남아 다음 Tick에서 이어진다.
                var restarted = false;
                while (true)
                {
                    var dueTime = GetDueTime();
                    var hasPendingSpawn = SpawnedCount < TotalSpawnCount;
                    var spawn = hasPendingSpawn ? schedule[SpawnedCount] : default;
                    var spawnDue = hasPendingSpawn && spawn.ScheduledTime <= dueTime;
                    if (StartsBeforeSpawn(dueTime, spawnDue, spawn))
                    {
                        var waveIndex = CurrentWave++;
                        WaveStarted?.Invoke(this, waveIndex);
                        continue;
                    }

                    if (spawnDue)
                    {
                        // 듣는 쪽이 예외를 던져도 같은 생성 요청을 다시 올리지 않는다.
                        SpawnedCount++;
                        SpawnRequested?.Invoke(this, spawn);
                        continue;
                    }

                    if (restarted || !Repeat || !IsFinished)
                    {
                        break;
                    }

                    // 끝난 회차의 완료 알림을 먼저 보낸다. 듣는 쪽이 반복을 끄면 다시 돌지 않는다.
                    NotifyFinished();
                    if (!Repeat)
                    {
                        break;
                    }

                    restarted = true;
                    Restart();
                    Repeated?.Invoke(this, Cycle);
                }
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
                    // 마지막 시작 또는 생성 요청과 완료 알림에서 모두 예외가 나면 첫 예외를 보낸다.
                }
                finally
                {
                    ticking = false;
                }
            }
        }

        private double GetDueTime()
        {
            var elapsed = Elapsed;
            return float.IsInfinity(elapsed) ? elapsedSeconds : elapsed;
        }

        private void Restart()
        {
            // 회차가 끝난 시각(마지막 웨이브 시작 또는 생성 요청 시각)부터 다음 회차의 시간을 잰다.
            // float로 반올림한 시각으로 판정하므로 아주 조금 음수가 될 수 있어 0으로 막는다.
            elapsedSeconds = Math.Max(0d, elapsedSeconds - cycleLength);
            CurrentWave = 0;
            SpawnedCount = 0;
            finishedNotified = false;
            Cycle++;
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

        private void NotifyFinished()
        {
            if (!IsFinished || finishedNotified)
            {
                return;
            }

            finishedNotified = true;
            Finished?.Invoke(this);
        }

        private static double GetCycleLength(RoundWaveDefinition round, List<WaveSpawn> schedule)
        {
            var length = 0d;
            foreach (var wave in round.Waves)
            {
                length = Math.Max(length, wave.StartTime);
            }

            foreach (var spawn in schedule)
            {
                length = Math.Max(length, spawn.ScheduledTime);
            }

            return length;
        }
    }
}
