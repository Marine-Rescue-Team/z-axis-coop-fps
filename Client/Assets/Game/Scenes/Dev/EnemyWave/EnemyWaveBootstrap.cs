using System.Collections.Generic;
using Game.MatchFlow;
using Game.Pooling;
using Game.Waves;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.EnemyWave
{
    /// <summary>개발 씬에서 웨이브와 풀 상태를 표시하고 Enter로 판을 다시 시작한다.</summary>
    public sealed class EnemyWaveBootstrap : MonoBehaviour
    {
        [SerializeField] private MatchRunner runner;
        [SerializeField] private WaveSpawner spawner;
        [SerializeField] private PoolService pool;

        private readonly List<PoolStats> stats = new List<PoolStats>();

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (runner != null && keyboard != null
                && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                runner.Restart();
            }
        }

        private void OnGUI()
        {
            // Layout과 Repaint 사이에 풀 목록이 바뀌어도 표시 줄 수는 같게 둔다.
            if (Event.current.type == EventType.Layout)
            {
                if (pool != null)
                {
                    pool.GetStats(stats);
                }
                else
                {
                    stats.Clear();
                }
            }

            var waveRunner = spawner != null ? spawner.Runner : null;
            var duration = waveRunner?.Duration ?? 0f;
            var elapsed = Mathf.Min(waveRunner?.Elapsed ?? 0f, duration);
            GUILayout.BeginArea(new Rect(10f, 10f, 390f, 190f), GUI.skin.box);
            GUILayout.Label("Enter: restart");
            GUILayout.Label($"Elapsed: {elapsed:0.0} / {duration:0.0} s");
            GUILayout.Label($"Wave: {waveRunner?.CurrentWave ?? 0} / {waveRunner?.WaveCount ?? 0}");
            GUILayout.Label($"Alive enemies: {(spawner != null ? spawner.AliveEnemyCount : 0)}");
            GUILayout.Label("Pool: active / inactive / peak / created");
            foreach (var row in stats)
            {
                var prefabName = row.Prefab != null ? row.Prefab.name : "(destroyed prefab)";
                GUILayout.Label($"{prefabName}: {row.Active} / {row.Inactive} / {row.PeakActive} / {row.TotalCreated}");
            }

            GUILayout.EndArea();
        }
    }
}
