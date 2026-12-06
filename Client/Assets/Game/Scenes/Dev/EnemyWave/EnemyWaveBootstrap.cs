using System.Collections.Generic;
using Game.MatchFlow;
using Game.Pooling;
using Game.Waves;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.EnemyWave
{
    /// <summary>
    /// 개발 씬에서 웨이브, 플레이어와 거점 체력, 풀 상태를 표시하고 Enter로 판을 다시 시작한다.
    /// 구운 NavMesh를 커밋하지 않도록 시작할 때 NavMeshSurface를 굽는다.
    /// </summary>
    public sealed class EnemyWaveBootstrap : MonoBehaviour
    {
        [SerializeField] private MatchRunner runner;
        [SerializeField] private WaveSpawner spawner;
        [SerializeField] private PoolService pool;

        [Tooltip("시작할 때 구울 맵의 NavMeshSurface. 맵 지오메트리만 수집하도록 설정한다.")]
        [SerializeField] private NavMeshSurface navMeshSurface;

        private readonly List<PoolStats> stats = new List<PoolStats>();

        private void Awake()
        {
            if (runner != null)
            {
                runner.MatchCreated += OnMatchCreated;
            }

            if (navMeshSurface != null)
            {
                navMeshSurface.BuildNavMesh();
            }
            else
            {
                Debug.LogWarning("EnemyWaveBootstrap: NavMeshSurface가 비어 있어 적이 곧장 거점으로 간다.", this);
            }
        }

        private void OnDestroy()
        {
            if (runner != null)
            {
                runner.MatchCreated -= OnMatchCreated;
            }
        }

        private void OnMatchCreated(MatchRunner source)
        {
            // 개발 씬 전용 풀을 비워 이전 판에서 날아오던 투척물도 회수한다.
            if (pool != null)
            {
                pool.DespawnAll();
            }
        }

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
            var player = runner != null ? runner.Player : null;
            var gate = runner != null ? runner.Current?.Base : null;
            GUILayout.BeginArea(new Rect(10f, 10f, 390f, 240f), GUI.skin.box);
            GUILayout.Label("Enter: restart");
            GUILayout.Label($"Elapsed: {elapsed:0.0} / {duration:0.0} s");
            GUILayout.Label($"Wave: {waveRunner?.CurrentWave ?? 0} / {waveRunner?.WaveCount ?? 0}");
            GUILayout.Label($"Alive enemies: {(spawner != null ? spawner.AliveEnemyCount : 0)}");
            GUILayout.Label(player != null ? $"Player HP: {player.CurrentHealth} / {player.MaxHealth}" : "Player HP: -");
            GUILayout.Label(gate != null
                ? $"Base: {gate.CurrentDurability} / {gate.MaxDurability}{(gate.IsDestroyed ? " (destroyed)" : string.Empty)}"
                : "Base: -");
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
