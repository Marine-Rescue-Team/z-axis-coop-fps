using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// 인원별 보정(기획서 "한 판의 흐름"): 판을 시작할 때의 인원수로 적 수와 보스 체력을 줄인다. 3명 1.0, 싱글 0.5.
    /// 보정은 판을 시작할 때 한 번 정하고, 중간에 인원이 줄어도 다시 계산하지 않는다(RoundFlow가 만들 때 한 번 받는다).
    /// <para>
    /// 적 수: 한 라운드(구성표 하나) 안에서 적 종류별 합계에 곱하고 반올림한다(0.5는 올림). 보정 전에 있던 종류는 최소 1마리.
    /// 줄인 합계는 같은 종류의 항목을 순서대로 지나며 나눈다(누적 마리 수를 비율대로 반올림). 0마리가 된 항목은 빠진다.
    /// 남은 항목의 첫 적 시각은 그대로이고, 2마리 이상이면 간격을 늘려 마지막 적 시각도 그대로다.
    /// 일반 구간이 끝나는 시각(보스 등장)은 RoundFlow가 보정 전 구성표 기준으로 잡는다.
    /// 보스 체력: 최대 체력에 곱하고 반올림한다. 최소 1.
    /// </para>
    /// </summary>
    public static class PlayerCountScaling
    {
        /// <summary>보정 1.0의 기준 인원. 기획서의 적 수와 보스 체력은 3명 기준이다.</summary>
        public const int FullPlayerCount = 3;

        /// <summary>싱글(1명)의 보정. 기획서 값.</summary>
        public const float SingleScale = 0.5f;

        /// <summary>
        /// 2명의 보정. 기획서는 2명 플레이가 없다고 하지만 통과 기준에 2명 보정이 미정으로 남아 있어 임시 값을 둔다.
        /// 1명(0.5)과 3명(1.0)의 가운데. 기획 확인이 필요하다.
        /// </summary>
        public const float TwoPlayerScale = 0.75f;

        /// <summary>인원수의 보정 값. 1~3명이 아니면 예외.</summary>
        public static float GetScale(int playerCount)
        {
            switch (playerCount)
            {
                case 1:
                    return SingleScale;
                case 2:
                    return TwoPlayerScale;
                case FullPlayerCount:
                    return 1f;
                default:
                    throw new ArgumentOutOfRangeException(nameof(playerCount));
            }
        }

        /// <summary>마리 수에 보정을 곱한다. 반올림(0.5는 올림), 최소 1.</summary>
        public static int ScaleCount(int count, float scale)
        {
            CheckScale(scale);
            if (count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            return Math.Max(1, (int)Math.Round(count * (double)scale, MidpointRounding.AwayFromZero));
        }

        /// <summary>체력에 보정을 곱한다. 반올림(0.5는 올림), 최소 1.</summary>
        public static int ScaleHealth(int health, float scale)
        {
            CheckScale(scale);
            if (health < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(health));
            }

            return Math.Max(1, (int)Math.Round(health * (double)scale, MidpointRounding.AwayFromZero));
        }

        /// <summary>보스 정의의 최대 체력에 보정을 곱한 정의. 보정이 1이면 받은 정의를 그대로 돌려준다.</summary>
        public static UnitDefinition ScaleBoss(UnitDefinition definition, float scale)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            var health = ScaleHealth(definition.MaxHealth, scale);
            return health == definition.MaxHealth ? definition : definition.WithMaxHealth(health);
        }

        /// <summary>
        /// 적 종류별 합계에 보정을 곱한 구성. 웨이브 시작 시각과 웨이브 수는 그대로이고, 남은 항목의 적 종류, 입구, 첫 적의 시각도 그대로다.
        /// 종류별 합계는 ScaleCount(합계, 보정)이고, 같은 종류의 항목을 웨이브 순서, 항목 순서대로 지나며
        /// 누적 마리 수를 같은 비율로 반올림해 나눈다. 0마리가 된 항목은 빠진다. 보정이 1이면 받은 구성을 그대로 돌려준다.
        /// </summary>
        public static RoundWaveDefinition ScaleWaves(RoundWaveDefinition round, float scale)
        {
            if (round == null)
            {
                throw new ArgumentNullException(nameof(round));
            }

            CheckScale(scale);
            if (scale == 1f)
            {
                return round;
            }

            var totals = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entry in round.Waves.SelectMany(wave => wave.Entries))
            {
                totals.TryGetValue(entry.EnemyId, out var total);
                totals[entry.EnemyId] = total + entry.Count;
            }

            var passed = new Dictionary<string, int>(StringComparer.Ordinal);
            var given = new Dictionary<string, int>(StringComparer.Ordinal);
            var waves = new List<WaveDefinition>();
            foreach (var wave in round.Waves)
            {
                var entries = new List<WaveSpawnEntry>();
                foreach (var entry in wave.Entries)
                {
                    var total = totals[entry.EnemyId];
                    var target = ScaleCount(total, scale);
                    passed.TryGetValue(entry.EnemyId, out var before);
                    given.TryGetValue(entry.EnemyId, out var givenBefore);
                    var after = before + entry.Count;
                    // 이 항목까지의 누적을 비율대로 반올림한다. 종류의 마지막 항목에서 누적은 정확히 target이 된다.
                    var givenAfter = (int)Math.Round((double)after * target / total, MidpointRounding.AwayFromZero);
                    passed[entry.EnemyId] = after;
                    given[entry.EnemyId] = givenAfter;
                    if (givenAfter > givenBefore)
                    {
                        entries.Add(ScaleEntry(entry, givenAfter - givenBefore));
                    }
                }

                waves.Add(new WaveDefinition(wave.StartTime, entries));
            }

            return new RoundWaveDefinition(round.Duration, round.EntranceCount, waves);
        }

        private static WaveSpawnEntry ScaleEntry(WaveSpawnEntry entry, int count)
        {
            var interval = entry.Interval;
            if (count != entry.Count && count > 1)
            {
                interval = (float)((double)entry.Interval * (entry.Count - 1) / (count - 1));
            }

            return new WaveSpawnEntry(entry.EnemyId, entry.Entrance, count, interval, entry.StartDelay);
        }

        private static void CheckScale(float scale)
        {
            if (!(scale > 0f && scale <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(scale));
            }
        }
    }
}
