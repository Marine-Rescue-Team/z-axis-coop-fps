using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Pooling.Tests
{
    public class PoolServiceTests
    {
        private readonly List<GameObject> created = new List<GameObject>();
        private readonly List<PoolStats> results = new List<PoolStats>();
        private PoolService pool;

        [SetUp]
        public void SetUp()
        {
            pool = Create("Pool").AddComponent<PoolService>();
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null)
                {
                    Object.DestroyImmediate(created[i]);
                }
            }

            created.Clear();
            results.Clear();
        }

        [Test]
        public void Despawn_Twice_StoresAndReusesInstanceOnlyOnce()
        {
            var prefab = Create("Enemy");
            prefab.AddComponent<PoolCallbackProbe>();
            var first = Spawn(prefab);

            pool.Despawn(first);
            pool.Despawn(first);

            Assert.That(first.activeSelf, Is.False);
            Assert.That(first.transform.parent, Is.SameAs(pool.transform));
            Assert.That(StatsFor(prefab).Inactive, Is.EqualTo(1));
            Assert.That(first.GetComponent<PoolCallbackProbe>().Calls,
                Is.EqualTo(new[] { "Spawned:active", "Despawned:active" }));
            Assert.That(Spawn(prefab), Is.SameAs(first));
            Assert.That(Spawn(prefab), Is.Not.SameAs(first));
        }

        [Test]
        public void SpawnAndDespawn_CallRootAndChildAfterPlacementWhileActive()
        {
            var prefab = Create("Enemy");
            prefab.AddComponent<PoolCallbackProbe>();
            var child = Create("Child");
            child.transform.SetParent(prefab.transform, false);
            child.AddComponent<PoolCallbackProbe>();
            var inactiveChild = Create("Inactive Child");
            inactiveChild.transform.SetParent(prefab.transform, false);
            inactiveChild.AddComponent<PoolCallbackProbe>();
            inactiveChild.SetActive(false);
            var position = new Vector3(3f, 2f, 1f);
            var rotation = Quaternion.Euler(0f, 90f, 0f);

            var instance = pool.Spawn(prefab, position, rotation);
            created.Add(instance);
            var probes = instance.GetComponentsInChildren<PoolCallbackProbe>(true);
            pool.Despawn(instance);

            Assert.That(probes, Has.Length.EqualTo(3));
            foreach (var probe in probes)
            {
                Assert.That(probe.Calls, Is.EqualTo(new[] { "Spawned:active", "Despawned:active" }));
                Assert.That(probe.SpawnPosition, Is.EqualTo(position));
                Assert.That(Quaternion.Angle(probe.SpawnRotation, rotation), Is.LessThan(0.01f));
            }
            Assert.That(instance.activeSelf, Is.False);
        }

        [Test]
        public void Spawn_PreservesCharacterControllerEnabledFlags()
        {
            var prefab = Create("Enemy");
            prefab.AddComponent<CharacterController>();
            var child = Create("Child");
            child.transform.SetParent(prefab.transform, false);
            child.AddComponent<CharacterController>().enabled = false;

            var instance = Spawn(prefab);
            pool.Despawn(instance);
            instance = Spawn(prefab);

            Assert.That(instance.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(instance.transform.GetChild(0).GetComponent<CharacterController>().enabled, Is.False);
        }

        [Test]
        public void PrewarmAndDespawn_UpdateEachPrefabsStats()
        {
            var firstPrefab = Create("First");
            var secondPrefab = Create("Second");
            pool.Prewarm(firstPrefab, 2);
            var first = Spawn(firstPrefab);
            Spawn(firstPrefab);
            Spawn(secondPrefab);
            pool.Despawn(first);

            var firstStats = StatsFor(firstPrefab);
            Assert.That(firstStats.Active, Is.EqualTo(1));
            Assert.That(firstStats.Inactive, Is.EqualTo(1));
            Assert.That(firstStats.PeakActive, Is.EqualTo(2));
            Assert.That(firstStats.TotalCreated, Is.EqualTo(2));
            var secondStats = StatsFor(secondPrefab);
            Assert.That(secondStats.Active, Is.EqualTo(1));
            Assert.That(secondStats.Inactive, Is.Zero);
            Assert.That(secondStats.PeakActive, Is.EqualTo(1));
            Assert.That(secondStats.TotalCreated, Is.EqualTo(1));
            Assert.That(results, Has.Count.EqualTo(2));
        }

        [Test]
        public void DespawnAll_ReturnsEveryActiveInstanceEvenWhenCallbackReturnsAnother()
        {
            var firstPrefab = Create("First");
            firstPrefab.AddComponent<PoolCallbackProbe>();
            var secondPrefab = Create("Second");
            var first = Spawn(firstPrefab);
            var second = Spawn(secondPrefab);
            first.GetComponent<PoolCallbackProbe>().Despawning = () => pool.Despawn(second);

            pool.DespawnAll();
            pool.DespawnAll();

            Assert.That(StatsFor(firstPrefab).Active, Is.Zero);
            Assert.That(StatsFor(firstPrefab).Inactive, Is.EqualTo(1));
            Assert.That(StatsFor(secondPrefab).Active, Is.Zero);
            Assert.That(StatsFor(secondPrefab).Inactive, Is.EqualTo(1));
        }

        [Test]
        public void Spawn_ReplacesDestroyedInactiveInstanceAndPrunesDestroyedActiveInstance()
        {
            var prefab = Create("Enemy");
            var active = Spawn(prefab);
            var returned = Spawn(prefab);
            pool.Despawn(returned);
            Object.DestroyImmediate(active);
            Object.DestroyImmediate(returned);

            var next = Spawn(prefab);

            Assert.That(next != null, Is.True);
            Assert.That(next, Is.Not.SameAs(returned));
            var stats = StatsFor(prefab);
            Assert.That(stats.Active, Is.EqualTo(1));
            Assert.That(stats.Inactive, Is.Zero);
            Assert.That(stats.PeakActive, Is.EqualTo(2));
            Assert.That(stats.TotalCreated, Is.EqualTo(3));
        }

        [Test]
        public void PrewarmConfiguredPools_UsesPerPrefabCapacityAndDoesNotCreateExtraInstances()
        {
            var prefab = Create("Enemy");
            var serialized = new SerializedObject(pool);
            var settings = serialized.FindProperty("prefabSettings");
            settings.arraySize = 1;
            var entry = settings.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            entry.FindPropertyRelative("prewarm").intValue = 3;
            entry.FindPropertyRelative("maxRetained").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            pool.PrewarmConfiguredPools();
            pool.PrewarmConfiguredPools();

            Assert.That(StatsFor(prefab).Inactive, Is.EqualTo(1));
            Assert.That(StatsFor(prefab).TotalCreated, Is.EqualTo(1));
            var first = Spawn(prefab);
            var second = Spawn(prefab);
            Assert.That(StatsFor(prefab).Active, Is.EqualTo(2));
            pool.Despawn(first);
            pool.Despawn(second);

            Assert.That(first != null, Is.True);
            Assert.That(second == null, Is.True);
            Assert.That(StatsFor(prefab).Inactive, Is.EqualTo(1));
            Assert.That(StatsFor(prefab).TotalCreated, Is.EqualTo(2));
        }

        [Test]
        public void Despawn_UnpooledInstance_DestroysIt()
        {
            var instance = Create("Unpooled");

            pool.Despawn(instance);

            Assert.That(instance == null, Is.True);
        }

        private GameObject Create(string name)
        {
            var instance = new GameObject(name);
            created.Add(instance);
            return instance;
        }

        private GameObject Spawn(GameObject prefab)
        {
            var instance = pool.Spawn(prefab, Vector3.zero, Quaternion.identity);
            created.Add(instance);
            return instance;
        }

        private PoolStats StatsFor(GameObject prefab)
        {
            pool.GetStats(results);
            return results.Find(stats => stats.Prefab == prefab);
        }
    }
}
