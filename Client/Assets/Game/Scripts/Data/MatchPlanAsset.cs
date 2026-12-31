using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 한 판의 라운드 계획. 라운드 순서대로 일반 구간의 웨이브 구성, 보스 구간에 내보낼 보스와
    /// 보스 구간에 함께 나올 일반 적의 웨이브 구성(선택, #254)을 적는다.
    /// 마지막 라운드가 최종전이다(기획서: 보스 3 + 보스 1, 2 재소환이므로 보스 셋).
    /// 최종전에서 어느 보스를 처치하면 승리하는지는 적 종류(EnemyTypeAsset.WinsMatchOnDefeat)가 정한다.
    /// 진행 규칙은 Core의 RoundFlow가 한다.
    /// </summary>
    [CreateAssetMenu(fileName = "MatchPlan", menuName = "Game/Match Plan")]
    public sealed class MatchPlanAsset : ScriptableObject
    {
        [Serializable]
        private sealed class Boss
        {
            [Tooltip("보스로 내보낼 적 종류 에셋.")]
            public EnemyTypeAsset enemy;

            [Tooltip("보스가 나올 입구 번호(0부터).")]
            [Min(0)] public int entrance;
        }

        [Serializable]
        private sealed class Round
        {
            [Tooltip("이 라운드 일반 구간의 웨이브 구성.")]
            public RoundWavesAsset waves;

            [Tooltip("일반 적이 모두 나온 뒤 내보낼 보스. 위에서부터 내보낸다.")]
            public Boss[] bosses = Array.Empty<Boss>();

            [Tooltip("보스 구간에 함께 나올 일반 적의 웨이브 구성(선택). 시각은 보스 구간 시작부터 잰다. 비우면 보스만 나온다. "
                + "보스를 처치해 구간이 끝나면 아직 나오지 않은 적은 나오지 않고, 다 나와도 반복하지 않는다.")]
            public RoundWavesAsset bossWaves;
        }

        [Tooltip("이 계획에 대한 메모(임시 데이터인지, 무엇으로 바꿀지 등). 게임 진행에는 쓰지 않는다.")]
        [SerializeField, TextArea] private string note;

        [Tooltip("라운드 순서. 마지막 라운드가 최종전이다.")]
        [SerializeField] private Round[] rounds = Array.Empty<Round>();

        public int RoundCount => rounds?.Length ?? 0;

        /// <summary>라운드 번호(0부터)의 웨이브 구성. 범위를 벗어나면 null.</summary>
        public RoundWavesAsset GetWaves(int roundIndex)
        {
            return rounds != null && roundIndex >= 0 && roundIndex < rounds.Length ? rounds[roundIndex]?.waves : null;
        }

        /// <summary>라운드 번호(0부터)의 보스 구간 웨이브 구성. 비어 있거나 범위를 벗어나면 null.</summary>
        public RoundWavesAsset GetBossWaves(int roundIndex)
        {
            return rounds != null && roundIndex >= 0 && roundIndex < rounds.Length ? rounds[roundIndex]?.bossWaves : null;
        }

        /// <summary>직렬화 값으로 라운드 계획을 만든다.</summary>
        /// <exception cref="ArgumentException">
        /// 라운드가 없거나, 비어 있는 라운드·웨이브 구성·보스 적 종류가 있거나, 웨이브 구성을 읽을 수 없는 경우.
        /// </exception>
        public IReadOnlyList<RoundPlan> ToRounds()
        {
            if (RoundCount == 0)
            {
                throw new ArgumentException("라운드가 없다.");
            }

            var plans = new List<RoundPlan>();
            for (var index = 0; index < rounds.Length; index++)
            {
                var round = rounds[index];
                if (round?.waves == null)
                {
                    throw new ArgumentException($"{index + 1}라운드의 웨이브 구성이 비어 있다.");
                }

                var bosses = new List<BossSpawn>();
                foreach (var boss in round.bosses ?? Array.Empty<Boss>())
                {
                    if (boss?.enemy == null || string.IsNullOrWhiteSpace(boss.enemy.Id))
                    {
                        throw new ArgumentException($"{index + 1}라운드에 적 종류가 비어 있는 보스가 있다.");
                    }

                    bosses.Add(new BossSpawn(boss.enemy.Id, boss.entrance, boss.enemy.WinsMatchOnDefeat));
                }

                plans.Add(new RoundPlan(round.waves.ToDefinition(), bosses, round.bossWaves != null ? round.bossWaves.ToDefinition() : null));
            }

            return plans;
        }

        /// <summary>입력한 ID의 적 에셋을 보스 목록에서 먼저, 없으면 각 라운드의 웨이브 구성(일반 구간, 보스 구간 순), 그래도 없으면 보스의 기술이 내보내는 적에서 찾는다.</summary>
        public bool TryFindEnemy(string id, out EnemyTypeAsset enemy)
        {
            enemy = null;
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            foreach (var round in rounds ?? Array.Empty<Round>())
            {
                foreach (var boss in round?.bosses ?? Array.Empty<Boss>())
                {
                    if (boss?.enemy != null && string.Equals(boss.enemy.Id, id, StringComparison.Ordinal))
                    {
                        enemy = boss.enemy;
                        return true;
                    }
                }
            }

            foreach (var round in rounds ?? Array.Empty<Round>())
            {
                if (round?.waves != null && round.waves.TryFindEnemy(id, out enemy))
                {
                    return true;
                }

                if (round?.bossWaves != null && round.bossWaves.TryFindEnemy(id, out enemy))
                {
                    return true;
                }
            }

            foreach (var type in EnemyTypes())
            {
                if (type.Skills == null)
                {
                    continue;
                }

                foreach (var summoned in type.Skills.SummonedTypes)
                {
                    if (summoned != null && string.Equals(summoned.Id, id, StringComparison.Ordinal))
                    {
                        enemy = summoned;
                        return true;
                    }
                }
            }

            enemy = null;
            return false;
        }

        // 보스 목록과 웨이브 구성에 든 모든 적 종류. 웨이브에 보스를 넣은 판도 있으므로 함께 본다.
        private IEnumerable<EnemyTypeAsset> EnemyTypes()
        {
            foreach (var round in rounds ?? Array.Empty<Round>())
            {
                foreach (var boss in round?.bosses ?? Array.Empty<Boss>())
                {
                    if (boss?.enemy != null)
                    {
                        yield return boss.enemy;
                    }
                }

                foreach (var waves in new[] { round?.waves, round?.bossWaves })
                {
                    if (waves == null)
                    {
                        continue;
                    }

                    foreach (var type in waves.EnemyTypes)
                    {
                        yield return type;
                    }
                }
            }
        }
    }
}
