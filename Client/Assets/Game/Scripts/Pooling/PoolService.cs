using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Pooling
{
    /// <summary>프리팹마다 로컬 풀을 유지한다. 동시 사용 수는 제한하지 않는다.</summary>
    public sealed class PoolService : MonoBehaviour, IObjectSpawner
    {
        [Serializable]
        private struct PrefabSettings
        {
            public GameObject prefab;
            [Min(0)] public int prewarm;
            [Min(0)] public int maxRetained;
        }

        private sealed class Pool
        {
            public readonly List<PooledInstance> Inactive = new List<PooledInstance>();
            public readonly HashSet<PooledInstance> Active = new HashSet<PooledInstance>();
            public readonly int MaxRetained;
            public int CompletedActiveCount;
            public int PeakActive;
            public int TotalCreated;
            public bool Disposed;

            public Pool(int maxRetained)
            {
                MaxRetained = maxRetained;
            }
        }

        private sealed class PooledInstance
        {
            public readonly GameObject GameObject;
            public readonly Pool Pool;
            public readonly IPoolable[] Callbacks;
            public readonly CharacterController[] Controllers;
            public readonly bool[] ControllerWasEnabled;
            public ulong Generation;
            public bool SpawnCompleted;

            public PooledInstance(GameObject gameObject, Pool pool)
            {
                GameObject = gameObject;
                Pool = pool;
                Callbacks = gameObject.GetComponentsInChildren<IPoolable>(true);
                Controllers = gameObject.GetComponentsInChildren<CharacterController>(true);
                ControllerWasEnabled = new bool[Controllers.Length];
            }
        }

        [Tooltip("개별 설정이 없는 프리팹의 최대 보관 수.")]
        [SerializeField, Min(0)] private int defaultMaxRetained = 32;

        [Tooltip("프리팹별 사전 생성 수와 최대 보관 수. 보관 수가 0이면 반환할 때 파괴한다.")]
        [SerializeField] private PrefabSettings[] prefabSettings = Array.Empty<PrefabSettings>();

        private readonly Dictionary<GameObject, Pool> pools = new Dictionary<GameObject, Pool>();
        private readonly Dictionary<GameObject, PooledInstance> owners = new Dictionary<GameObject, PooledInstance>();
        private readonly List<PooledInstance> pendingDestruction = new List<PooledInstance>();
        private readonly List<(PooledInstance Instance, ulong Generation)> activeSnapshot =
            new List<(PooledInstance Instance, ulong Generation)>();
        private Transform stagingRoot;
        private bool disposing;

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (disposing)
            {
                throw new InvalidOperationException("정리 중인 풀에서는 꺼낼 수 없다.");
            }

            pendingDestruction.RemoveAll(ForgetDestroyed);
            var pool = GetPool(prefab);
            PruneDestroyed(pool);
            var last = pool.Inactive.Count - 1;
            var instance = last >= 0 ? pool.Inactive[last] : CreateInstance(prefab, pool);
            if (last >= 0)
            {
                pool.Inactive.RemoveAt(last);
            }

            var generation = ++instance.Generation;
            Place(instance, position, rotation);
            if (instance.GameObject == null || pool.Disposed)
            {
                DestroyPooled(instance);
                return null;
            }

            pool.Active.Add(instance);
            instance.GameObject.SetActive(true);
            if (!NotifySpawned(instance, generation))
            {
                return null;
            }

            // 콜백 실행 중인 다른 스폰은 아직 반환될 수 있으므로 최고 동시 사용 수에서 제외한다.
            instance.SpawnCompleted = true;
            pool.CompletedActiveCount++;
            pool.PeakActive = Math.Max(pool.PeakActive, pool.CompletedActiveCount);
            return instance.GameObject;
        }

        public void Despawn(GameObject instance)
        {
            pendingDestruction.RemoveAll(ForgetDestroyed);
            if (instance == null)
            {
                return;
            }

            if (!owners.TryGetValue(instance, out var pooled))
            {
                DestroyInstance(instance);
                return;
            }

            var pool = pooled.Pool;
            // 콜백에서 같은 인스턴스를 다시 반환해도 한 번만 처리한다.
            if (disposing || pool.Disposed || !pool.Active.Remove(pooled))
            {
                return;
            }

            EndCompletedSpawn(pooled);
            NotifyDespawned(pooled);
            if (instance != null)
            {
                instance.SetActive(false);
            }

            if (instance == null || disposing || pool.Disposed)
            {
                DestroyPooled(pooled);
                return;
            }

            pool.Inactive.RemoveAll(ForgetDestroyed);
            if (pool.Inactive.Count >= pool.MaxRetained)
            {
                DestroyPooled(pooled);
                return;
            }

            instance.transform.SetParent(transform, false);
            // 부모 변경을 듣는 콜백에서도 다른 인스턴스를 반환하거나 풀을 정리할 수 있다.
            if (instance == null || disposing || pool.Disposed || pool.Inactive.Count >= pool.MaxRetained)
            {
                DestroyPooled(pooled);
                return;
            }

            pool.Inactive.Add(pooled);
        }

        /// <summary>최대 보관 수 안에서 비활성 인스턴스를 count개까지 채운다.</summary>
        public void Prewarm(GameObject prefab, int count)
        {
            if (disposing)
            {
                return;
            }

            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            var pool = GetPool(prefab);
            pool.Inactive.RemoveAll(ForgetDestroyed);
            var target = Math.Min(count, pool.MaxRetained);
            while (pool.Inactive.Count < target)
            {
                var instance = CreateInstance(prefab, pool);
                if (disposing || pool.Disposed)
                {
                    DestroyPooled(instance);
                    return;
                }

                pool.Inactive.Add(instance);
            }
        }

        /// <summary>현재 통계로 결과 목록을 채운다. 누적 생성 수에는 외부에서 파괴된 인스턴스도 포함한다.</summary>
        public void GetStats(List<PoolStats> results)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            pendingDestruction.RemoveAll(ForgetDestroyed);
            PruneDestroyedPools();
            results.Clear();
            foreach (var item in pools)
            {
                var pool = item.Value;
                PruneDestroyed(pool);
                results.Add(new PoolStats(item.Key, pool.Active.Count, pool.Inactive.Count,
                    pool.PeakActive, pool.TotalCreated));
            }
        }

        /// <summary>호출 시점에 빌려 준 인스턴스를 모두 반환한다.</summary>
        /// <remarks>다른 주인이 관리하는 인스턴스도 회수한다. 그 주인이 직접 정리할 때는 호출하지 않는다.</remarks>
        public void DespawnAll()
        {
            // 재진입한 호출은 같은 목록의 뒷부분을 사용하고, 빠져나갈 때 그 부분만 비운다.
            var start = activeSnapshot.Count;
            try
            {
                foreach (var pool in pools.Values)
                {
                    pool.Active.RemoveWhere(ForgetDestroyedActive);
                    foreach (var instance in pool.Active)
                    {
                        activeSnapshot.Add((instance, instance.Generation));
                    }
                }

                var end = activeSnapshot.Count;
                for (var i = start; i < end; i++)
                {
                    var (instance, generation) = activeSnapshot[i];
                    if (IsCurrentRental(instance, generation))
                    {
                        Despawn(instance.GameObject);
                    }
                }
            }
            finally
            {
                activeSnapshot.RemoveRange(start, activeSnapshot.Count - start);
            }
        }

        private void Awake()
        {
            PrewarmConfiguredPools();
        }

        internal void PrewarmConfiguredPools()
        {
            foreach (var settings in prefabSettings)
            {
                if (settings.prefab != null && settings.prewarm > 0)
                {
                    Prewarm(settings.prefab, settings.prewarm);
                }
            }
        }

        private void OnDestroy()
        {
            disposing = true;
            foreach (var instance in new List<GameObject>(owners.Keys))
            {
                if (instance != null)
                {
                    DestroyInstance(instance);
                }
            }

            if (stagingRoot != null)
            {
                DestroyInstance(stagingRoot.gameObject);
            }
        }

        private Pool GetPool(GameObject prefab)
        {
            if (prefab == null)
            {
                throw new ArgumentNullException(nameof(prefab));
            }

            if (pools.TryGetValue(prefab, out var pool))
            {
                return pool;
            }

            var maxRetained = defaultMaxRetained;
            foreach (var settings in prefabSettings)
            {
                if (settings.prefab == prefab)
                {
                    maxRetained = settings.maxRetained;
                    break;
                }
            }

            pool = new Pool(Math.Max(0, maxRetained));
            pools.Add(prefab, pool);
            return pool;
        }

        private Transform GetStagingRoot()
        {
            if (stagingRoot == null)
            {
                var staging = new GameObject("Pool Staging");
                staging.SetActive(false);
                stagingRoot = staging.transform;
                stagingRoot.SetParent(transform, false);
            }

            return stagingRoot;
        }

        private PooledInstance CreateInstance(GameObject prefab, Pool pool)
        {
            // 활성 프리팹도 배치 전에 OnEnable이 호출되지 않게 비활성 부모 아래에서 복제한다.
            var instance = Instantiate(prefab, GetStagingRoot(), false);
            instance.SetActive(false);
            instance.transform.SetParent(transform, false);
            var pooled = new PooledInstance(instance, pool);
            owners.Add(instance, pooled);
            pool.TotalCreated++;
            return pooled;
        }

        private static void Place(PooledInstance instance, Vector3 position, Quaternion rotation)
        {
            var controllers = instance.Controllers;
            for (var i = 0; i < controllers.Length; i++)
            {
                var controller = controllers[i];
                var wasEnabled = controller != null && controller.enabled;
                instance.ControllerWasEnabled[i] = wasEnabled;
                if (wasEnabled)
                {
                    controller.enabled = false;
                }
            }

            var instanceTransform = instance.GameObject.transform;
            instanceTransform.SetParent(null, false);
            if (instanceTransform != null)
            {
                instanceTransform.SetPositionAndRotation(position, rotation);
            }

            for (var i = 0; i < controllers.Length; i++)
            {
                if (instance.ControllerWasEnabled[i] && controllers[i] != null)
                {
                    controllers[i].enabled = true;
                }
            }
        }

        private static bool IsCurrentRental(PooledInstance instance, ulong generation)
        {
            return instance.GameObject != null && !instance.Pool.Disposed
                && instance.Generation == generation && instance.Pool.Active.Contains(instance);
        }

        private static bool NotifySpawned(PooledInstance instance, ulong generation)
        {
            foreach (var poolable in instance.Callbacks)
            {
                if (!IsCurrentRental(instance, generation))
                {
                    return false;
                }

                var component = (UnityEngine.Object)poolable;
                if (component != null)
                {
                    try
                    {
                        poolable.OnSpawned();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, component);
                    }
                }
            }

            return IsCurrentRental(instance, generation);
        }

        private static void NotifyDespawned(PooledInstance instance)
        {
            foreach (var poolable in instance.Callbacks)
            {
                var component = (UnityEngine.Object)poolable;
                if (component != null)
                {
                    try
                    {
                        poolable.OnDespawned();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, component);
                    }
                }
            }
        }

        private void PruneDestroyed(Pool pool)
        {
            pool.Active.RemoveWhere(ForgetDestroyedActive);
            pool.Inactive.RemoveAll(ForgetDestroyed);
        }

        private void PruneDestroyedPools()
        {
            while (true)
            {
                KeyValuePair<GameObject, Pool> destroyed = default;
                foreach (var item in pools)
                {
                    if (item.Key == null)
                    {
                        destroyed = item;
                        break;
                    }
                }

                var pool = destroyed.Value;
                if (pool == null)
                {
                    return;
                }

                // 파괴 중의 콜백으로 다시 호출되어도 이미 분리한 풀은 건드리지 않는다.
                pools.Remove(destroyed.Key);
                pool.Disposed = true;
                foreach (var instance in pool.Active)
                {
                    DestroyPooled(instance);
                }

                foreach (var instance in pool.Inactive)
                {
                    DestroyPooled(instance);
                }

                pool.Active.Clear();
                pool.Inactive.Clear();
            }
        }

        private static void EndCompletedSpawn(PooledInstance instance)
        {
            if (instance.SpawnCompleted)
            {
                instance.SpawnCompleted = false;
                instance.Pool.CompletedActiveCount--;
            }
        }

        private bool ForgetDestroyedActive(PooledInstance instance)
        {
            if (!ForgetDestroyed(instance))
            {
                return false;
            }

            EndCompletedSpawn(instance);
            return true;
        }

        private bool ForgetDestroyed(PooledInstance instance)
        {
            if (instance.GameObject != null)
            {
                return false;
            }

            owners.Remove(instance.GameObject);
            return true;
        }

        private void DestroyPooled(PooledInstance instance)
        {
            if (instance.GameObject != null)
            {
                DestroyInstance(instance.GameObject);
                if (instance.GameObject != null)
                {
                    // 플레이 중의 Destroy는 프레임 끝에 실행되므로 그때까지 소유권을 기억한다.
                    pendingDestruction.Add(instance);
                    return;
                }
            }

            owners.Remove(instance.GameObject);
        }

        private static void DestroyInstance(GameObject instance)
        {
            if (Application.isPlaying)
            {
                Destroy(instance);
            }
            else
            {
                DestroyImmediate(instance);
            }
        }
    }
}
