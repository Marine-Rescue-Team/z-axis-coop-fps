using System;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Game.Waves;
using Mirror;

namespace Game.Net
{
    /// <summary>
    /// 서버의 라운드와 웨이브 진행을 모든 클라에 보낸다(#329). MatchSync 프리팹에 함께 있어 방마다 하나다.
    /// 클라에서는 HUD가 읽는 자리(MatchViews.Rounds, MatchViews.Waves)를 채운다. 대기 중에는 RoundCount와 WaveCount가 0이라 아무것도 보이지 않는다.
    /// 바뀐 값은 한 묶음으로 가므로 라운드와 웨이브가 어긋난 채 보이지 않는다.
    /// </summary>
    public sealed class RoundSync : NetworkBehaviour, IRoundView, IWaveView
    {
        [SyncVar] private int round;
        [SyncVar] private int roundCount;
        [SyncVar] private RoundSection section;
        [SyncVar] private int currentWave;
        [SyncVar] private int waveCount;
        [SyncVar] private int cycle;

        // 지금 라운드의 일반 구간이 시작된 시각. 서버의 NetworkTime.localTime이다.
        [SyncVar(hook = nameof(OnNormalStarted))] private double normalStartedAt;

        // 서버
        private MatchRunner runner;
        private WaveSpawner spawner;
        private WaveRunner normalWaves;

        // 클라: 위의 시각을 이 PC의 시계로 바꾼 것.
        private double localNormalStartedAt;

        public int Round => round;

        public int RoundCount => roundCount;

        public RoundSection Section => section;

        public float NormalElapsed =>
            section == RoundSection.Normal ? (float)Math.Max(0d, NetworkTime.localTime - localNormalStartedAt) : 0f;

        public int CurrentWave => currentWave;

        public int WaveCount => waveCount;

        public int Cycle => cycle;

        public override void OnStartServer()
        {
            runner = FindAnyObjectByType<MatchRunner>();
            spawner = FindAnyObjectByType<WaveSpawner>();
        }

        // 이번 프레임의 웨이브와 재시작이 끝난 뒤에 본다. Mirror는 그 뒤에 바뀐 값만 보낸다.
        private void LateUpdate()
        {
            if (!isServer)
            {
                return;
            }

            var rounds = runner != null ? runner.Rounds : null;
            round = rounds?.Round ?? 0;
            roundCount = rounds?.RoundCount ?? 0;
            section = rounds?.Section ?? RoundSection.Normal;

            var waves = spawner != null ? spawner.Runner : null;
            currentWave = waves?.CurrentWave ?? 0;
            waveCount = waves?.WaveCount ?? 0;
            cycle = waves?.Cycle ?? 0;

            // 라운드가 시작될 때마다(재시작 포함) WaveRunner가 새것이 된다.
            if (rounds != null && rounds.Section == RoundSection.Normal && !ReferenceEquals(rounds.Waves, normalWaves))
            {
                normalWaves = rounds.Waves;
                normalStartedAt = NetworkTime.localTime - normalWaves.TotalElapsed;
            }
        }

        // 보낸 순간까지 흐른 시간을 빼서 바꾼다. 접속 직후에는 NetworkTime.time이 아직 맞지 않아, 쓰면 지난 시작 안내가 다시 보인다.
        private void OnNormalStarted(double oldValue, double newValue)
        {
            localNormalStartedAt = NetworkTime.localTime - (NetworkClient.connection.remoteTimeStamp - newValue);
        }

        public override void OnStartClient()
        {
            MatchViews.Rounds = this;
            MatchViews.Waves = this;
        }

        public override void OnStopClient()
        {
            Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void Clear()
        {
            if (ReferenceEquals(MatchViews.Rounds, this))
            {
                MatchViews.Rounds = null;
            }

            if (ReferenceEquals(MatchViews.Waves, this))
            {
                MatchViews.Waves = null;
            }
        }
    }
}
