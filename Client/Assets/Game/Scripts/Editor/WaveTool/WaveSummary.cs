using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Game.Core;

namespace Game.WaveTool.Editor
{
    /// <summary>
    /// 한 라운드 일반 구간의 요약. 기획자가 난이도를 가늠하도록 적 종류별 수, 마지막 스폰 시각, 시간 구간별 스폰 수, 입구별 수를 센다.
    /// 게임과 같은 계산(WaveSchedule.Build: 시각, 입구 돌림)으로 펼친 스폰 목록을 세므로 게임에서 나오는 것과 같다.
    /// 인원별 보정은 PlayerCountScaling.ScaleWaves로 줄인 구성을 넘기면 된다(ForPlayers).
    /// <para>
    /// Match 씬 입구 수(spawnableEntrances)를 주면 그 수를 넘는 입구의 스폰은 게임(WaveSpawner)처럼 나오지 않는 것으로 보고
    /// 합계·종류별·시간 구간·마지막 스폰에서 빼고 Dropped로 따로 센다. 입구별 수에는 그대로 둔다(어느 입구 때문인지 보이게).
    /// </para>
    /// </summary>
    internal sealed class WaveSummary
    {
        /// <summary>요약을 만드는 스폰 수 상한. 넘으면 만들지 않는다(적 한 마리당 한 항목을 펼치므로 에디터가 멈추지 않게).</summary>
        internal const int MaxSpawns = 20000;

        /// <summary>시간 구간 칸 수 상한.</summary>
        internal const int MaxBuckets = 600;

        /// <summary>적 종류 ID와 수. 처음 나오는 순서(스폰 시각순)다.</summary>
        public IReadOnlyList<(string EnemyId, int Count)> CountsByEnemy { get; }

        /// <summary>게임에서 실제로 나오는 수.</summary>
        public int Total { get; }

        /// <summary>Match 씬 입구 수를 넘는 입구로 정해져 나오지 않는 수.</summary>
        public int Dropped { get; }

        /// <summary>마지막 스폰 시각, 초. 나오는 스폰이 없으면 null.</summary>
        public float? LastSpawnTime { get; }

        /// <summary>입구 번호(0부터)별 수. 길이는 라운드 입구 수 이상이다(범위를 넘는 입구 번호가 있으면 그만큼 길다).</summary>
        public IReadOnlyList<int> CountsByEntrance { get; }

        public float BucketSeconds { get; }

        /// <summary>
        /// 시간 구간별 스폰 수. i번째 칸은 [i × 구간, (i+1) × 구간) 초. 라운드 길이와 마지막 스폰 시각 가운데 늦은 쪽까지 덮는다.
        /// </summary>
        public IReadOnlyList<int> CountsByBucket { get; }

        private WaveSummary(IReadOnlyList<(string, int)> countsByEnemy, int total, int dropped, float? lastSpawnTime,
            IReadOnlyList<int> countsByEntrance, float bucketSeconds, IReadOnlyList<int> countsByBucket)
        {
            CountsByEnemy = countsByEnemy;
            Total = total;
            Dropped = dropped;
            LastSpawnTime = lastSpawnTime;
            CountsByEntrance = countsByEntrance;
            BucketSeconds = bucketSeconds;
            CountsByBucket = countsByBucket;
        }

        /// <summary>요약을 만들 수 있는 크기인지. 아니면 이유를 돌려준다(펼치기 전에 수와 시각만으로 판단한다).</summary>
        public static string CheckSize(RoundWaveDefinition round, float bucketSeconds)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            var spawns = 0L;
            var span = (double)round.Duration;
            foreach (var wave in round.Waves)
            {
                foreach (var entry in wave.Entries)
                {
                    spawns += entry.Count;
                    span = Math.Max(span, (double)wave.StartTime + entry.StartDelay + (double)entry.Interval * (entry.Count - 1));
                }
            }

            if (spawns > MaxSpawns)
            {
                return $"스폰이 {spawns}마리라 요약을 만들지 않습니다(최대 {MaxSpawns}).";
            }

            if (double.IsInfinity(span) || span / bucketSeconds > MaxBuckets)
            {
                return $"시각이 너무 커서 요약을 만들지 않습니다(구간 {MaxBuckets}칸 초과).";
            }

            return null;
        }

        public static WaveSummary Build(RoundWaveDefinition round, float bucketSeconds, int? spawnableEntrances = null)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            if (!(bucketSeconds > 0f) || float.IsInfinity(bucketSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(bucketSeconds));
            }

            var sizeProblem = CheckSize(round, bucketSeconds);
            if (sizeProblem != null)
            {
                throw new ArgumentOutOfRangeException(nameof(round), sizeProblem);
            }

            var all = WaveSchedule.Build(round);
            var entranceLength = Math.Max(round.EntranceCount, all.Count == 0 ? 0 : all.Max(spawn => spawn.Entrance) + 1);
            var byEntrance = new int[entranceLength];
            foreach (var spawn in all)
            {
                byEntrance[spawn.Entrance]++;
            }

            var spawns = spawnableEntrances.HasValue
                ? all.Where(spawn => spawn.Entrance < spawnableEntrances.Value).ToList()
                : all;
            var byEnemy = new List<(string EnemyId, int Count)>();
            foreach (var spawn in spawns)
            {
                var index = byEnemy.FindIndex(item => item.EnemyId == spawn.EnemyId);
                if (index < 0)
                {
                    byEnemy.Add((spawn.EnemyId, 1));
                }
                else
                {
                    byEnemy[index] = (spawn.EnemyId, byEnemy[index].Count + 1);
                }
            }

            float? last = spawns.Count == 0 ? (float?)null : spawns[spawns.Count - 1].Time;
            var span = Math.Max(round.Duration, last ?? 0f);
            // 라운드 길이가 구간의 배수이면 [길이, 길이 + 구간) 칸은 비므로 만들지 않는다. 그 시각에 스폰이 있을 때만 만든다.
            var bucketCount = Math.Max(1, (int)Math.Ceiling(span / bucketSeconds));
            if (last.HasValue)
            {
                bucketCount = Math.Max(bucketCount, (int)Math.Floor(last.Value / bucketSeconds) + 1);
            }

            var byBucket = new int[bucketCount];
            foreach (var spawn in spawns)
            {
                byBucket[(int)Math.Floor(spawn.Time / bucketSeconds)]++;
            }

            return new WaveSummary(byEnemy, spawns.Count, all.Count - spawns.Count, last, byEntrance, bucketSeconds, byBucket);
        }

        /// <summary>판 시작 인원수(1~3)의 보정을 적용한 요약. 게임의 RoundFlow와 같은 보정(PlayerCountScaling.ScaleWaves)이다.</summary>
        public static WaveSummary ForPlayers(RoundWaveDefinition round, int playerCount, float bucketSeconds,
            int? spawnableEntrances = null)
        {
            return Build(PlayerCountScaling.ScaleWaves(round, PlayerCountScaling.GetScale(playerCount)), bucketSeconds,
                spawnableEntrances);
        }

        /// <summary>
        /// 보스가 나오는 시각(라운드 시작부터, 초). 게임은 라운드 길이가 아니라 보정 전 구성표의
        /// 마지막 웨이브 시작과 마지막 스폰 가운데 늦은 시각에 일반 구간을 끝내고 바로 보스를 내보낸다
        /// (RoundFlow가 WaveRunner.GetEndTime으로 정한다. 인원 보정으로 적이 줄어도 이 시각은 그대로다).
        /// </summary>
        public static float BossTime(RoundWaveDefinition round)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            var end = 0d;
            foreach (var wave in round.Waves)
            {
                end = Math.Max(end, wave.StartTime);
                foreach (var entry in wave.Entries)
                {
                    end = Math.Max(end, (double)wave.StartTime + entry.StartDelay + (double)entry.Interval * (entry.Count - 1));
                }
            }

            return (float)end;
        }
    }

    /// <summary>웨이브 툴 화면의 글자. 기획자에게 보이는 번호는 1부터다.</summary>
    internal static class WaveToolText
    {
        /// <summary>초를 "분:초"로. 소수점이 있으면 한 자리까지(예: 95 → "1:35", 5.5 → "0:05.5").</summary>
        public static string FormatTime(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds))
            {
                return "-";
            }

            var sign = seconds < 0f ? "-" : string.Empty;
            var tenths = (long)Math.Round(Math.Abs((double)seconds) * 10.0, MidpointRounding.AwayFromZero);
            var minutes = tenths / 600;
            var secondTenths = tenths % 600;
            var whole = secondTenths / 10;
            var fraction = secondTenths % 10;
            return fraction == 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}{1}:{2:00}", sign, minutes, whole)
                : string.Format(CultureInfo.InvariantCulture, "{0}{1}:{2:00}.{3}", sign, minutes, whole, fraction);
        }

        /// <summary>항목 입구 드롭다운의 선택지. 0번이 "돌아가며"(-1)이고 그 뒤가 1번…N번이다.</summary>
        public static string[] EntryEntranceOptions(int entranceCount)
        {
            return new[] { "돌아가며" }.Concat(EntranceOptions(entranceCount)).ToArray();
        }

        /// <summary>입구 번호(0부터) 0…N-1을 화면 글자 "1번"…"N번"으로.</summary>
        public static string[] EntranceOptions(int entranceCount)
        {
            return Enumerable.Range(0, Math.Max(0, entranceCount)).Select(EntranceLabel).ToArray();
        }

        public static string EntranceLabel(int entrance)
        {
            return entrance == WaveSpawnEntry.AllEntrances ? "돌아가며" : $"{entrance + 1}번";
        }

        /// <summary>라운드 탭 이름. 마지막 라운드는 보스 구간이 최종전이다.</summary>
        public static string RoundLabel(int roundIndex, int roundCount)
        {
            return roundIndex == roundCount - 1 ? $"{roundIndex + 1}라운드 (최종전)" : $"{roundIndex + 1}라운드";
        }
    }
}
