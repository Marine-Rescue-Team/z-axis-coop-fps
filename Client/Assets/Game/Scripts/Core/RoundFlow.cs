using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// 한 판의 라운드 진행(기획서 "한 판의 흐름"). 라운드마다 일반 구간 → 보스 구간 → 2초 전환을 거쳐 다음 라운드로 가고,
    /// 마지막 라운드(최종전)의 보스 구간이 끝나면 Cleared가 된다. 승리 조건(IVictoryCondition)으로 Match에 넘기면
    /// Cleared가 된 뒤의 Match.Tick에서 승리한다. 패배는 Match가 이벤트에서 먼저 확정하므로 같은 순간이면 패배다.
    /// <para>
    /// 일반 구간: 그 라운드의 WaveRunner를 흘린다. 일반 적이 모두 나오면(WaveRunner.IsFinished) 보스 구간으로 넘어간다.
    /// 보스 구간: 들어갈 때 보스마다 BossSpawnRequested를 올린다. 내보내는 쪽은 만든 유닛을 TrackBoss로 알려 준다.
    /// 알려 준 보스가 모두 쓰러지거나 빠지면 끝난다. 알려 준 보스가 없으면 다음 Tick에 바로 끝난다(멈춰 있지 않게).
    /// 처치하면 승리하는 보스(#296): 최종전에서는 BossSpawn.WinsMatchOnDefeat인 보스(가짜 산타)가 하나라도 쓰러지거나 빠지면
    /// 다른 보스가 남아 있어도 보스 구간이 끝난다. 남은 보스와 일반 적은 그대로 둔다. 그런 보스가 없으면 모두 처치해야 끝난다.
    /// 보스 구간의 일반 적(#254): 계획에 보스 구간 구성(RoundPlan.BossWaves)이 있으면 보스 구간에 들어갈 때 그 구성의 새 WaveRunner로
    /// Waves를 바꾸고(SectionChanged 전에), 보스 구간 동안 흘린다. 시각은 보스 구간 시작부터 잰다. 인원별 보정은 일반 구간과 같다.
    /// 보스를 처치해 구간이 끝나면 아직 나오지 않은 적은 더 나오지 않고(그 Tick에는 웨이브를 흘리지 않는다), 이미 나온 적은 그대로 둔다.
    /// 구성이 다 나와도 반복하지 않는다. 구성이 없으면 Waves는 일반 구간의 것 그대로이고 보스 구간 동안 흐르지 않는다.
    /// 전환: TransitionDuration초 뒤 다음 라운드의 일반 구간을 새 WaveRunner로 시작한다. 남은 일반 적은 그대로 둔다.
    /// </para>
    /// <para>
    /// 시간은 Tick으로만 흐르고 한 번의 Tick에서 구간은 많아야 한 번 바뀐다(일반 구간은 웨이브를 흘린 뒤 바로 보스 구간이 될 수 있다).
    /// 판이 끝났는지는 보지 않는다. 진행 중일 때만 Tick을 부르는 것은 부르는 쪽이 한다.
    /// 재시작은 새 RoundFlow를 만드는 것이다(새 판마다 1라운드부터).
    /// </para>
    /// <para>
    /// 인원별 보정(#197): 만들 때 받은 판 시작 인원수로 보정(PlayerScale)을 한 번 정한다. 중간에 인원이 줄어도 다시 계산하지 않는다.
    /// 각 라운드의 WaveRunner는 보정한 웨이브 구성(PlayerCountScaling.ScaleWaves)으로 만들고, 끝 시각은 보정 전 구성표 기준으로 잡는다
    /// (인원과 관계없이 보스가 같은 시각에 나온다). CurrentPlan은 보정 전의 계획이다.
    /// 보스 체력은 보스를 만드는 쪽이 PlayerScale로 줄인다(PlayerCountScaling.ScaleBoss). 보스의 체력 값은 적 종류 데이터에 있기 때문이다.
    /// </para>
    /// </summary>
    public sealed class RoundFlow : IVictoryCondition
    {
        /// <summary>보스 처치 뒤 다음 라운드까지의 전환 시간, 초(기획서의 2초).</summary>
        public const float TransitionDuration = 2f;

        private readonly RoundPlan[] rounds;
        private readonly List<Unit> bosses = new List<Unit>();

        // bosses 가운데 처치하면 승리하는 보스. 최종전에서만 담긴다.
        private readonly List<Unit> victoryBosses = new List<Unit>();
        private double transitionElapsed;
        private bool busy;

        // 이번 보스 구간에 보스 구간 구성의 WaveRunner(Waves)를 흘리는 중이다.
        private bool bossWavesRunning;

        // 지금 BossSpawnRequested로 요청 중인 보스가 처치하면 승리하는 보스다. 그 알림 안의 TrackBoss가 본다.
        private bool requestingVictoryBoss;

        /// <summary>라운드 수. 마지막 라운드가 최종전이다.</summary>
        public int RoundCount => rounds.Length;

        /// <summary>판을 시작할 때의 인원수(1~3). 보정을 정한 값이며 판 중간에 바뀌지 않는다.</summary>
        public int PlayerCount { get; }

        /// <summary>인원별 보정. 적 수와 보스 체력에 곱한다(3명 1.0, 싱글 0.5).</summary>
        public float PlayerScale { get; }

        /// <summary>지금 라운드 번호. 1부터.</summary>
        public int Round { get; private set; }

        public RoundSection Section { get; private set; }

        public bool IsFinalRound => Round == RoundCount;

        /// <summary>최종전의 보스 구간이 끝났다(승리 조건). 처치하면 승리하는 보스를 처치했거나 보스를 모두 처치했다.</summary>
        public bool IsCleared => Section == RoundSection.Cleared;

        /// <summary>지금 라운드의 계획.</summary>
        public RoundPlan CurrentPlan => rounds[Round - 1];

        /// <summary>
        /// 지금 구간의 웨이브 진행. 라운드가 바뀔 때 새것으로 바뀌고, 보스 구간 구성이 있으면 보스 구간에 들어갈 때도 바뀐다.
        /// 전환 중에는 끝난 라운드의 마지막 것(보스 구간 구성이 있었으면 그것)이다.
        /// </summary>
        public WaveRunner Waves { get; private set; }

        /// <summary>전환이 끝나기까지 남은 시간, 초. 전환 중이 아니면 0.</summary>
        public float TransitionRemaining => Section == RoundSection.Transition
            ? (float)Math.Max(0d, TransitionDuration - transitionElapsed)
            : 0f;

        /// <summary>이번 보스 구간에서 내보내 추적 중인 보스 수.</summary>
        public int BossCount => bosses.Count;

        /// <summary>이번 보스 구간에서 아직 살아 있는 보스 수.</summary>
        public int AliveBossCount
        {
            get
            {
                var count = 0;
                foreach (var boss in bosses)
                {
                    if (IsAlive(boss))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>구간이나 라운드가 바뀐 직후 불린다. 상태를 모두 바꾼 뒤에 올린다.</summary>
        public event Action<RoundFlow> SectionChanged;

        /// <summary>보스 구간이 시작될 때 보스마다 한 번씩 불린다. SectionChanged 다음에 올린다.</summary>
        public event Action<RoundFlow, BossSpawn> BossSpawnRequested;

        /// <param name="rounds">라운드 순서대로의 계획. 비어 있거나 null이 있으면 예외.</param>
        /// <param name="playerCount">판을 시작할 때의 인원수(1~3). 생략하면 기획서 기준인 3명(보정 1.0). 범위를 벗어나면 예외.</param>
        public RoundFlow(IReadOnlyList<RoundPlan> rounds, int playerCount = PlayerCountScaling.FullPlayerCount)
        {
            var copy = rounds?.ToArray();
            if (copy == null || copy.Length == 0 || Array.Exists(copy, round => round == null))
            {
                throw new ArgumentOutOfRangeException(nameof(rounds));
            }

            PlayerScale = PlayerCountScaling.GetScale(playerCount);
            PlayerCount = playerCount;
            this.rounds = copy;
            Round = 1;
            Section = RoundSection.Normal;
            Waves = CreateWaves(copy[0].Waves);
        }

        public void Tick(float deltaTime)
        {
            if (busy || !(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            busy = true;
            try
            {
                switch (Section)
                {
                    case RoundSection.Normal:
                        Waves.Tick(deltaTime);
                        if (Section == RoundSection.Normal && Waves.IsFinished)
                        {
                            EnterBoss();
                        }

                        break;
                    case RoundSection.Boss:
                        // 보스를 먼저 본다. 구간이 끝났으면 이번 Tick에는 보스 구간의 일반 적을 더 내보내지 않는다.
                        if (IsBossSectionOver())
                        {
                            FinishBoss();
                        }
                        else if (bossWavesRunning)
                        {
                            Waves.Tick(deltaTime);
                        }

                        break;
                    case RoundSection.Transition:
                        transitionElapsed += deltaTime;
                        if (transitionElapsed >= TransitionDuration)
                        {
                            StartRound(Round + 1);
                        }

                        break;
                }
            }
            finally
            {
                busy = false;
            }
        }

        /// <summary>
        /// 이번 보스 구간의 보스로 추적한다. 보스 구간이 아니거나, null이거나, 이미 추적 중이면 false.
        /// BossSpawnRequested 안에서 만든 유닛을 넘긴다. 처치하면 승리하는 보스인지는 그때 요청 중인 보스로 정하므로,
        /// 알림 밖에서 넘긴 유닛은 보통 보스로 추적한다.
        /// </summary>
        public bool TrackBoss(Unit boss)
        {
            if (boss == null || Section != RoundSection.Boss || bosses.Contains(boss))
            {
                return false;
            }

            bosses.Add(boss);
            if (requestingVictoryBoss)
            {
                victoryBosses.Add(boss);
            }

            return true;
        }

        /// <summary>
        /// 개발용 건너뛰기. 지금 구간을 바로 끝내고 다음 구간으로 넘어간다.
        /// 일반 구간 → 남은 일반 적을 내보내지 않고 보스 구간, 보스 구간 → 살아 있는 보스를 쓰러뜨리고 전환(최종전이면 Cleared),
        /// 전환 → 다음 라운드. Cleared이거나 Tick 또는 알림 도중이면 아무 일도 하지 않고 false.
        /// 보스가 아닌 적은 건드리지 않는다. 개발용 키(RoundSkipInput)는 이것을 부르기 전에 나와 있는 적을 모두 쓰러뜨린다.
        /// </summary>
        public bool SkipSection()
        {
            if (busy || Section == RoundSection.Cleared)
            {
                return false;
            }

            busy = true;
            try
            {
                switch (Section)
                {
                    case RoundSection.Normal:
                        EnterBoss();
                        break;
                    case RoundSection.Boss:
                        // 목록을 복사해 둔다. 쓰러짐 알림을 듣는 쪽이 무엇을 하든 이번 보스들만 쓰러뜨린다.
                        foreach (var boss in bosses.ToArray())
                        {
                            if (IsAlive(boss))
                            {
                                boss.TakeDamage(new DamageInfo(boss.CurrentHealth, DamageKind.NormalAttack));
                            }
                        }

                        FinishBoss();
                        break;
                    case RoundSection.Transition:
                        StartRound(Round + 1);
                        break;
                }
            }
            finally
            {
                busy = false;
            }

            return true;
        }

        /// <summary>최종전의 보스 구간이 끝났으면(IsCleared) true. 상태를 바꾸지 않는다.</summary>
        public bool IsMet(Match match)
        {
            return IsCleared;
        }

        private void EnterBoss()
        {
            Section = RoundSection.Boss;
            bosses.Clear();
            victoryBosses.Clear();
            bossWavesRunning = CurrentPlan.HasBossWaves;
            if (bossWavesRunning)
            {
                Waves = CreateWaves(CurrentPlan.BossWaves);
            }

            SectionChanged?.Invoke(this);
            foreach (var boss in CurrentPlan.Bosses)
            {
                requestingVictoryBoss = IsFinalRound && boss.WinsMatchOnDefeat;
                try
                {
                    BossSpawnRequested?.Invoke(this, boss);
                }
                finally
                {
                    requestingVictoryBoss = false;
                }
            }
        }

        /// <summary>처치하면 승리하는 보스가 하나라도 쓰러지거나 빠졌거나(최종전), 살아 있는 보스가 없다.</summary>
        private bool IsBossSectionOver()
        {
            return victoryBosses.Exists(boss => !IsAlive(boss)) || AliveBossCount == 0;
        }

        private void FinishBoss()
        {
            bosses.Clear();
            victoryBosses.Clear();
            bossWavesRunning = false;
            transitionElapsed = 0d;
            Section = IsFinalRound ? RoundSection.Cleared : RoundSection.Transition;
            SectionChanged?.Invoke(this);
        }

        private void StartRound(int round)
        {
            Round = round;
            Section = RoundSection.Normal;
            transitionElapsed = 0d;
            Waves = CreateWaves(rounds[round - 1].Waves);
            SectionChanged?.Invoke(this);
        }

        private WaveRunner CreateWaves(RoundWaveDefinition waves)
        {
            // 보정으로 적이 줄어도 일반 구간이 끝나는 시각(보스 등장)은 보정 전 구성표와 같게 한다.
            return new WaveRunner(PlayerCountScaling.ScaleWaves(waves, PlayerScale), WaveRunner.GetEndTime(waves));
        }

        private static bool IsAlive(Unit unit)
        {
            return !unit.IsRemoved && unit.State == UnitLifeState.Alive;
        }
    }
}
