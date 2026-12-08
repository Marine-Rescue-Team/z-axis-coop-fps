using Game.Core;
using Game.MatchFlow;
using Game.Waves;
using UnityEngine;

namespace Game.MatchScene
{
    /// <summary>
    /// 빌드한 실행 파일에서 웨이브가 실제로 도는지 Player.log로 확인하기 위한 로그. MatchStateLog와 같은 조건
    /// (개발 빌드 또는 실행 인자 -matchLog)에서만 "[Wave] ..." 줄을 남긴다. 그 밖에는 아무 일도 하지 않는다.
    /// 같은 오브젝트의 WaveSpawner를 듣고, 새 판마다 바뀌는 WaveRunner에 다시 붙는다.
    /// </summary>
    [RequireComponent(typeof(WaveSpawner))]
    public sealed class MatchWaveLog : MonoBehaviour
    {
        private WaveSpawner spawner;
        private WaveRunner subscribed;

        private void Awake()
        {
            if (!MatchStateLog.IsEnabled())
            {
                enabled = false;
                return;
            }

            spawner = GetComponent<WaveSpawner>();
            spawner.RunnerChanged += OnRunnerChanged;
            Subscribe(spawner.Runner);
        }

        private void OnDestroy()
        {
            if (spawner != null)
            {
                spawner.RunnerChanged -= OnRunnerChanged;
            }

            Subscribe(null);
        }

        private void OnRunnerChanged(WaveSpawner source)
        {
            Subscribe(source.Runner);
            if (source.Runner != null)
            {
                Debug.Log($"[Wave] round ready: {source.Runner.WaveCount} waves, {source.Runner.TotalSpawnCount} spawns, {source.Runner.Duration:0} s");
            }
        }

        private void Subscribe(WaveRunner runner)
        {
            if (subscribed != null)
            {
                subscribed.WaveStarted -= OnWaveStarted;
                subscribed.SpawnRequested -= OnSpawnRequested;
                subscribed.Finished -= OnFinished;
                subscribed.Repeated -= OnRepeated;
            }

            subscribed = runner;
            if (subscribed != null)
            {
                subscribed.WaveStarted += OnWaveStarted;
                subscribed.SpawnRequested += OnSpawnRequested;
                subscribed.Finished += OnFinished;
                subscribed.Repeated += OnRepeated;
            }
        }

        private static void OnWaveStarted(WaveRunner runner, int wave)
        {
            // 웨이브 번호는 0부터 오므로 1부터 적는다.
            Debug.Log($"[Wave] wave {wave + 1} / {runner.WaveCount} started at {runner.Elapsed:0.0} s");
        }

        private static void OnSpawnRequested(WaveRunner runner, WaveSpawn spawn)
        {
            Debug.Log($"[Wave] spawn {spawn.EnemyId} at entrance {spawn.Entrance} ({runner.SpawnedCount} / {runner.TotalSpawnCount})");
        }

        private static void OnFinished(WaveRunner runner)
        {
            Debug.Log($"[Wave] all {runner.TotalSpawnCount} spawns done at {runner.Elapsed:0.0} s");
        }

        private static void OnRepeated(WaveRunner runner, int cycle)
        {
            // 반복한 회차 번호(1부터)와 라운드 시작부터 흐른 전체 시간을 적는다.
            Debug.Log($"[Wave] round repeat {cycle} at {runner.TotalElapsed:0.0} s");
        }
    }
}
