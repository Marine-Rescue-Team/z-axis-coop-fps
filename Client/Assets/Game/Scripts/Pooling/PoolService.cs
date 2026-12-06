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
            public readonly List<GameObject> Inactive = new List<GameObject>();
            public readonly HashSet<GameObject> Active = new HashSet<GameObject>();
            public readonly int MaxRetained;
            public int PeakActive;
            public int TotalCreated;

            public Pool(int maxRetained)
            {
                MaxRetained = maxRetained;
            }
        }

        [Tooltip("개별 설정이 없는 프리팹의 최대 보관 수.")]
        [SerializeField, Min(0)] private int defaultMaxRetained = 32;

        [Tooltip("프리팹별 사전 생성 수와 최대 보관 수. 보관 수가 0이면 반환할 때 파괴한다.")]
        [SerializeField] private PrefabSettings[] prefabSettings = Array.Empty<PrefabSettings>();

        private readonly Dictionary<GameObject, Pool> pools = new Dictionary<GameObject, Pool>();
        private readonly Dictionary<GameObject, Pool> owners = new Dictionary<GameObject, Pool>();
        private readonly List<GameObject> pendingDestruction = new List<GameObject>();
        private Transform stagingRoot;
        private bool disposing;

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (disposing)
            {
                throw new InvalidOperationException("정리 중인 풀에서는 꺼낼 수 없다.");
            }

            var pool = GetPool(prefab);
            PruneDestroyed(pool);
            var last = pool.Inactive.Count - 1;
            var instance = last >= 0 ? pool.Inactive[last] : CreateInstance(prefab, pool);
            if (last >= 0)
            {
                pool.Inactive.RemoveAt(last);
            }

            Place(instance, position, rotation);
            pool.Active.Add(instance);
            pool.PeakActive = Math.Max(pool.PeakActive, pool.Active.Count);
            instance.SetActive(true);
            NotifySpawned(instance, pool);
            return instance != null && pool.Active.Contains(instance) ? instance : null;
        }

        public void Despawn(GameObject instance)
        {
            if (instance == null || disposing)
            {
                return;
            }

            pendingDestruction.RemoveAll(ForgetDestroyed);
            if (!owners.TryGetValue(instance, out var pool))
            {
                DestroyInstance(instance);
                return;
            }

            // 콜백에서 같은 인스턴스를 다시 반환해도 한 번만 처리한다.
            if (!pool.Active.Remove(instance))
            {
                return;
            }

            NotifyDespawned(instance);
            if (instance == null)
            {
                owners.Remove(instance);
                return;
            }

            instance.SetActive(false);
            if (instance == null)
            {
                owners.Remove(instance);
                return;
            }

            pool.Inactive.RemoveAll(ForgetDestroyed);
            if (pool.Inactive.Count >= pool.MaxRetained)
            {
                // 플레이 중의 Destroy는 프레임 끝에 실행되므로 그때까지 소유권을 기억한다.
                if (Application.isPlaying)
                {
                    pendingDestruction.Add(instance);
                }
                else
                {
                    owners.Remove(instance);
                }

                DestroyInstance(instance);
                return;
            }

            instance.transform.SetParent(transform, false);
            pool.Inactive.Add(instance);
        }

        /// <summary>최대 보관 수 안에서 비활성 인스턴스를 count개까지 채운다.</summary>
        public void Prewarm(GameObject prefab, int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            var pool = GetPool(prefab);
            pool.Inactive.RemoveAll(ForgetDestroyed);
            var target = Math.Min(count, pool.MaxRetained);
            while (pool.Inactive.Count < target)
            {
                pool.Inactive.Add(CreateInstance(prefab, pool));
            }
        }

        /// <summary>현재 통계로 결과 목록을 채운다. 누적 생성 수에는 외부에서 파괴된 인스턴스도 포함한다.</summary>
        public void GetStats(List<PoolStats> results)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            results.Clear();
            pendingDestruction.RemoveAll(ForgetDestroyed);
            foreach (var item in pools)
            {
                var pool = item.Value;
                PruneDestroyed(pool);
                results.Add(new PoolStats(item.Key, pool.Active.Count, pool.Inactive.Count,
                    pool.PeakActive, pool.TotalCreated));
            }
        }

        public void DespawnAll()
        {
            var active = new List<GameObject>();
            foreach (var pool in pools.Values)
            {
                pool.Active.RemoveWhere(ForgetDestroyed);
                active.AddRange(pool.Active);
            }

            foreach (var instance in active)
            {
                Despawn(instance);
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

        private GameObject CreateInstance(GameObject prefab, Pool pool)
        {
            // 활성 프리팹도 배치 전에 OnEnable이 호출되지 않게 비활성 부모 아래에서 복제한다.
            var instance = Instantiate(prefab, GetStagingRoot(), false);
            instance.SetActive(false);
            instance.transform.SetParent(transform, false);
            owners.Add(instance, pool);
            pool.TotalCreated++;
            return instance;
        }

        private static void Place(GameObject instance, Vector3 position, Quaternion rotation)
        {
            var controllers = instance.GetComponentsInChildren<CharacterController>(true);
            var restoreCount = 0;
            foreach (var controller in controllers)
            {
                if (controller.enabled)
                {
                    controller.enabled = false;
                    controllers[restoreCount++] = controller;
                }
            }

            instance.transform.SetParent(null, false);
            instance.transform.SetPositionAndRotation(position, rotation);
            for (var i = 0; i < restoreCount; i++)
            {
                controllers[i].enabled = true;
            }
        }

        private static void NotifySpawned(GameObject instance, Pool pool)
        {
            if (instance == null || !pool.Active.Contains(instance))
            {
                return;
            }

            foreach (var component in instance.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (instance == null || !pool.Active.Contains(instance))
                {
                    break;
                }

                if (component != null && component is IPoolable poolable)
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
        }

        private static void NotifyDespawned(GameObject instance)
        {
            foreach (var component in instance.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component != null && component is IPoolable poolable)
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
            pool.Active.RemoveWhere(ForgetDestroyed);
            pool.Inactive.RemoveAll(ForgetDestroyed);
        }

        private bool ForgetDestroyed(GameObject instance)
        {
            if (instance != null)
            {
                return false;
            }

            owners.Remove(instance);
            return true;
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
