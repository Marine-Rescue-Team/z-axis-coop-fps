using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>한 라운드의 웨이브 구성. 스폰 시각과 입구 순환은 Core에서 계산한다.</summary>
    [CreateAssetMenu(fileName = "RoundWaves", menuName = "Game/Round Waves")]
    public sealed class RoundWavesAsset : ScriptableObject
    {
        [Serializable]
        private sealed class Entry
        {
            [Tooltip("스폰할 적 종류 에셋.")]
            public EnemyTypeAsset enemy;

            [Tooltip("입구 번호(0부터). -1이면 이 항목 안에서 입구를 순서대로 돌린다.")]
            [Min(WaveSpawnEntry.AllEntrances)] public int entrance = WaveSpawnEntry.AllEntrances;

            [Tooltip("이 항목에서 스폰할 적 수.")]
            [Min(1)] public int count = 1;

            [Tooltip("한 마리씩 스폰하는 간격, 초. 0이면 한꺼번에 내보낸다.")]
            [Min(0f)] public float interval;

            [Tooltip("웨이브가 시작되고 첫 스폰까지 기다릴 초.")]
            [Min(0f)] public float startDelay;

            public WaveSpawnEntry ToDefinition()
            {
                return new WaveSpawnEntry(enemy.Id, entrance, count, interval, startDelay);
            }
        }

        [Serializable]
        private sealed class Wave
        {
            [Tooltip("인스펙터와 기획 도구에 표시할 웨이브 이름.")]
            public string name;

            [Tooltip("라운드 시작부터 이 웨이브 시작까지의 초.")]
            [Min(0f)] public float startTime;

            [Tooltip("같은 시각에는 위에 있는 항목부터 스폰한다.")]
            public Entry[] entries = Array.Empty<Entry>();
        }

        [Tooltip("라운드 일반 구간 길이, 초.")]
        [SerializeField, Min(0.01f)] private float duration = 60f;

        [Tooltip("이 라운드에서 사용하는 입구 수.")]
        [SerializeField, Min(1)] private int entranceCount = 3;

        [Tooltip("시작 시간이 같은 웨이브는 위에 있는 것부터 시작한다.")]
        [SerializeField] private Wave[] waves = Array.Empty<Wave>();

        /// <summary>직렬화된 라운드 입구 수.</summary>
        public int EntranceCount => entranceCount;

        /// <summary>직렬화 값으로 라운드 정의를 만든다.</summary>
        /// <remarks>
        /// 참조가 비어 있는 웨이브와 항목, 적 에셋 참조가 없거나 적 ID가 비어 있거나 공백뿐인 항목은 건너뛴다.
        /// 라운드 입구 수 이상의 입구 번호, 라운드 길이 이후의 스폰, 적 유닛 데이터와 프리팹 누락은
        /// <see cref="Validate"/>에서 확인한다.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">
        /// 라운드 길이가 0 이하이거나 입구 수가 1 미만인 경우.
        /// 남은 웨이브나 항목의 시작 시각, 스폰 간격 또는 첫 스폰 지연이 음수인 경우.
        /// 이 시간 값이나 라운드 길이가 NaN 또는 무한대인 경우.
        /// 남은 항목의 입구 번호가 -1 미만이거나 스폰 수가 1 미만인 경우.
        /// </exception>
        public RoundWaveDefinition ToDefinition()
        {
            return BuildDefinition();
        }

        /// <summary>웨이브에 든 적 종류. 같은 종류가 여러 번 나올 수 있다.</summary>
        public IEnumerable<EnemyTypeAsset> EnemyTypes
        {
            get
            {
                foreach (var wave in waves ?? Array.Empty<Wave>())
                {
                    foreach (var entry in wave?.entries ?? Array.Empty<Entry>())
                    {
                        if (entry?.enemy != null)
                        {
                            yield return entry.enemy;
                        }
                    }
                }
            }
        }

        /// <summary>입력한 ID의 첫 번째 적 에셋을 찾는다. 같은 ID의 서로 다른 적은 Validate에서 확인할 수 있다.</summary>
        public bool TryFindEnemy(string id, out EnemyTypeAsset enemy)
        {
            enemy = null;
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            foreach (var wave in waves ?? Array.Empty<Wave>())
            {
                foreach (var entry in wave?.entries ?? Array.Empty<Entry>())
                {
                    var candidate = entry?.enemy;
                    if (candidate != null && string.Equals(candidate.Id, id, StringComparison.Ordinal))
                    {
                        enemy = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>직렬화 값과 스폰 편성을 검사한다. 웨이브와 항목 번호는 인스펙터 배열 기준이다.</summary>
        public List<WaveProblem> Validate()
        {
            var problems = new List<WaveProblem>();
            var sources = new List<(int WaveIndex, List<int> EntryIndices)>();
            RoundWaveDefinition definition;
            try
            {
                definition = BuildDefinition(problems, sources);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                problems.Add(new WaveProblem(-1, -1, DescribeOutOfRange(exception.ParamName)));
                return problems;
            }

            foreach (var problem in WaveSchedule.Validate(definition))
            {
                // 빈 라운드와 웨이브는 직렬화 배열이 비어 있을 때만 보고한다.
                if (problem.WaveIndex < 0)
                {
                    if (waves == null || waves.Length == 0)
                    {
                        problems.Add(problem);
                    }

                    continue;
                }

                var source = sources[problem.WaveIndex];
                if (problem.EntryIndex < 0 && waves[source.WaveIndex].entries?.Length > 0)
                {
                    continue;
                }

                var entryIndex = problem.EntryIndex < 0 ? -1 : source.EntryIndices[problem.EntryIndex];
                problems.Add(new WaveProblem(source.WaveIndex, entryIndex, problem.Message));
            }

            return problems;
        }

        private RoundWaveDefinition BuildDefinition(List<WaveProblem> problems = null,
            List<(int WaveIndex, List<int> EntryIndices)> sources = null)
        {
            var definitions = new List<(WaveDefinition Definition, int WaveIndex, List<int> EntryIndices)>();
            var knownEnemies = problems != null ? new Dictionary<string, EnemyTypeAsset>(StringComparer.Ordinal) : null;
            var reportedMissingData = problems != null ? new HashSet<EnemyTypeAsset>() : null;
            var serializedWaves = waves ?? Array.Empty<Wave>();
            for (var waveIndex = 0; waveIndex < serializedWaves.Length; waveIndex++)
            {
                var wave = serializedWaves[waveIndex];
                if (wave == null)
                {
                    problems?.Add(new WaveProblem(waveIndex, -1, "웨이브가 비어 있다."));
                    continue;
                }

                var entries = new List<WaveSpawnEntry>();
                var entryIndices = sources != null ? new List<int>() : null;
                var serializedEntries = wave.entries ?? Array.Empty<Entry>();
                for (var entryIndex = 0; entryIndex < serializedEntries.Length; entryIndex++)
                {
                    var entry = serializedEntries[entryIndex];
                    var enemy = entry?.enemy;
                    if (enemy == null || string.IsNullOrWhiteSpace(enemy.Id))
                    {
                        problems?.Add(new WaveProblem(waveIndex, entryIndex, "적 종류 에셋 또는 ID가 비어 있다."));
                        continue;
                    }

                    if (knownEnemies != null)
                    {
                        ValidateEnemy(enemy, knownEnemies, reportedMissingData, waveIndex, entryIndex, problems);
                    }

                    try
                    {
                        entries.Add(entry.ToDefinition());
                        entryIndices?.Add(entryIndex);
                    }
                    catch (ArgumentOutOfRangeException exception) when (problems != null)
                    {
                        problems.Add(new WaveProblem(waveIndex, entryIndex, DescribeOutOfRange(exception.ParamName)));
                    }
                }

                try
                {
                    definitions.Add((new WaveDefinition(wave.startTime, entries), waveIndex, entryIndices));
                }
                catch (ArgumentOutOfRangeException exception) when (problems != null)
                {
                    problems.Add(new WaveProblem(waveIndex, -1, DescribeOutOfRange(exception.ParamName)));
                }
            }

            if (sources != null)
            {
                // Core가 정렬한 웨이브 번호를 인스펙터 배열의 번호로 되돌린다.
                foreach (var item in definitions.OrderBy(item => item.Definition.StartTime))
                {
                    sources.Add((item.WaveIndex, item.EntryIndices));
                }
            }

            return new RoundWaveDefinition(duration, entranceCount, definitions.Select(item => item.Definition).ToArray());
        }

        private static void ValidateEnemy(EnemyTypeAsset enemy, Dictionary<string, EnemyTypeAsset> knownEnemies,
            HashSet<EnemyTypeAsset> reportedMissingData, int waveIndex, int entryIndex, List<WaveProblem> problems)
        {
            if (!knownEnemies.TryGetValue(enemy.Id, out var known))
            {
                knownEnemies.Add(enemy.Id, enemy);
            }
            else if (known != enemy)
            {
                problems.Add(new WaveProblem(waveIndex, entryIndex, $"적 종류 ID '{enemy.Id}'가 중복됐다."));
            }

            if ((enemy.Unit == null || enemy.Prefab == null) && reportedMissingData.Add(enemy))
            {
                problems.Add(new WaveProblem(waveIndex, entryIndex, $"적 종류 '{enemy.Id}'의 유닛 데이터 또는 프리팹이 비어 있다."));
            }
        }

        private static string DescribeOutOfRange(string parameter)
        {
            return parameter switch
            {
                nameof(duration) => "라운드 길이는 0초보다 큰 유한한 값이어야 한다.",
                nameof(entranceCount) => "라운드 입구 수는 1 이상이어야 한다.",
                nameof(Wave.startTime) => "웨이브 시작 시각은 0초 이상의 유한한 값이어야 한다.",
                nameof(Entry.entrance) => "입구 번호는 -1 이상이어야 한다.",
                nameof(Entry.count) => "스폰 수는 1 이상이어야 한다.",
                nameof(Entry.interval) => "스폰 간격은 0초 이상의 유한한 값이어야 한다.",
                nameof(Entry.startDelay) => "첫 스폰 지연은 0초 이상의 유한한 값이어야 한다.",
                _ => "웨이브 구성 값이 허용 범위를 벗어났다."
            };
        }
    }
}
