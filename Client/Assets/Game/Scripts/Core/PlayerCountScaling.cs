using System;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// 인원별 보정(기획서 "한 판의 흐름"): 판을 시작할 때의 인원수로 적 수와 보스 체력을 줄인다. 3명 1.0, 싱글 0.5.
    /// 보정은 판을 시작할 때 한 번 정하고, 중간에 인원이 줄어도 다시 계산하지 않는다(RoundFlow가 만들 때 한 번 받는다).
    /// <para>
    /// 적 수: 웨이브의 생성 항목마다 마리 수에 곱하고 반올림한다(0.5는 올림). 항목마다 최소 1마리는 남긴다.
    /// 줄어든 항목은 첫 적과 마지막 적이 나오는 시각이 그대로가 되도록 간격을 늘린다(라운드 길이가 바뀌지 않게).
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
        /// 웨이브 구성의 항목마다 마리 수에 보정을 곱한 구성. 웨이브 시작 시각, 적 종류, 입구, 첫 적의 시각은 그대로다.
        /// 마리 수가 줄면 마지막 적의 시각이 그대로가 되도록 간격을 늘린다. 보정이 1이면 받은 구성을 그대로 돌려준다.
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

            var waves = round.Waves
                .Select(wave => new WaveDefinition(wave.StartTime, wave.Entries.Select(entry => ScaleEntry(entry, scale)).ToArray()))
                .ToArray();
            return new RoundWaveDefinition(round.Duration, round.EntranceCount, waves);
        }

        private static WaveSpawnEntry ScaleEntry(WaveSpawnEntry entry, float scale)
        {
            var count = ScaleCount(entry.Count, scale);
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
