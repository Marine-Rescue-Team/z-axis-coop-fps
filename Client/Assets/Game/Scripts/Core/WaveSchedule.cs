using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>웨이브 구성을 시간순 생성 목록으로 펼치고 구성 오류를 찾는다.</summary>
    public static class WaveSchedule
    {
        public static List<WaveSpawn> Build(RoundWaveDefinition round)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            var spawns = new List<WaveSpawn>();
            for (var waveIndex = 0; waveIndex < round.Waves.Count; waveIndex++)
            {
                var wave = round.Waves[waveIndex];
                foreach (var entry in wave.Entries)
                {
                    for (var index = 0; index < entry.Count; index++)
                    {
                        var entrance = entry.Entrance == WaveSpawnEntry.AllEntrances
                            ? index % round.EntranceCount
                            : entry.Entrance;
                        spawns.Add(new WaveSpawn(GetSpawnTime(wave, entry, index), waveIndex, entry.EnemyId, entrance));
                    }
                }
            }

            // OrderBy는 시각이 같을 때 웨이브, 항목, 생성 순번 순서를 유지한다.
            return spawns.OrderBy(spawn => spawn.ScheduledTime).ToList();
        }

        public static List<WaveProblem> Validate(RoundWaveDefinition round)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            var problems = new List<WaveProblem>();
            if (round.Waves.Count == 0)
            {
                problems.Add(new WaveProblem(-1, -1, "라운드에 웨이브가 없다."));
            }

            for (var waveIndex = 0; waveIndex < round.Waves.Count; waveIndex++)
            {
                var wave = round.Waves[waveIndex];
                if (wave.Entries.Count == 0)
                {
                    problems.Add(new WaveProblem(waveIndex, -1, "웨이브에 생성 항목이 없다."));
                }

                for (var entryIndex = 0; entryIndex < wave.Entries.Count; entryIndex++)
                {
                    var entry = wave.Entries[entryIndex];
                    if (entry.Entrance >= round.EntranceCount)
                    {
                        problems.Add(new WaveProblem(waveIndex, entryIndex, "입구 번호가 범위를 벗어났다."));
                    }

                    if (GetSpawnTime(wave, entry, entry.Count - 1) > round.Duration)
                    {
                        problems.Add(new WaveProblem(waveIndex, entryIndex, "라운드가 끝난 뒤에 생성되는 적이 있다."));
                    }
                }
            }

            return problems;
        }

        private static double GetSpawnTime(WaveDefinition wave, WaveSpawnEntry entry, int index)
        {
            var time = (double)wave.StartTime + entry.StartDelay + (double)entry.Interval * index;
            var rounded = (float)time;
            // 공개 시각이 같은 생성은 같은 시각으로 다룬다. float 범위를 넘으면 실제 시각을 쓴다.
            return float.IsInfinity(rounded) ? time : rounded;
        }
    }
}
