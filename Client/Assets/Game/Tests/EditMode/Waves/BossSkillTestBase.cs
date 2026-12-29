using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Waves.Tests
{
    /// <summary>보스 기술 테스트가 함께 쓰는 판. 실제 에셋과 프리팹을 평평한 바닥에 내보낸다. 판 계획이 없어 인원 보정은 1(3명)이다.</summary>
    public abstract class BossSkillTestBase
    {
        protected readonly List<Object> objects = new List<Object>();
        protected readonly List<UnitLink> spawned = new List<UnitLink>();
        protected MatchRunner matchRunner;
        protected WaveSpawner spawner;
        protected EnemyContext context;

        [SetUp]
        public void SetUp()
        {
            var floor = NewObject("Floor");
            floor.AddComponent<BoxCollider>().size = new Vector3(400f, 1f, 400f);
            floor.transform.position = Vector3.down * 0.5f;
            Physics.SyncTransforms();
            matchRunner = NewObject("MatchRunner").AddComponent<MatchRunner>();
            var pool = NewObject("Pool").AddComponent<PoolService>();
            spawner = NewObject("WaveSpawner").AddComponent<WaveSpawner>();
            context = NewObject("EnemyContext").AddComponent<EnemyContext>();
            var initializer = NewObject("WaveEnemyInitializer").AddComponent<WaveEnemyInitializer>();
            var round = ScriptableObject.CreateInstance<RoundWavesAsset>();
            objects.Add(round);

            var data = new SerializedObject(spawner);
            data.FindProperty("runner").objectReferenceValue = matchRunner;
            data.FindProperty("pool").objectReferenceValue = pool;
            data.FindProperty("round").objectReferenceValue = round;
            var entrances = data.FindProperty("entrances");
            entrances.arraySize = round.EntranceCount;
            for (var index = 0; index < entrances.arraySize; index++)
            {
                entrances.GetArrayElementAtIndex(index).objectReferenceValue = NewObject($"Entrance {index}").transform;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            spawner.EnemySpawned += (_, link, _) =>
            {
                spawned.Add(link);
                objects.Add(link.gameObject);
            };
            initializer.Attach(spawner, matchRunner, context, pool);
            spawner.Attach(matchRunner);
            matchRunner.Restart();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(spawner.gameObject);
            for (var index = objects.Count - 1; index >= 0; index--)
            {
                if (objects[index] != null)
                {
                    Object.DestroyImmediate(objects[index]);
                }
            }

            objects.Clear();
            spawned.Clear();
            MatchViews.Clear();
        }

        protected GameObject Wall(Vector3 center, Vector3 size)
        {
            var wall = NewObject("Wall");
            wall.AddComponent<BoxCollider>().size = size;
            wall.transform.position = center;
            Physics.SyncTransforms();
            return wall;
        }

        protected UnitLink Summon(string type, float x)
        {
            var unit = spawner.Summon(Load(type), new Vector3(x, 0f, 0f), Quaternion.identity);
            Assert.That(unit, Is.Not.Null, type);
            Assert.That(UnitLink.TryFind(unit, out var link), Is.True);
            Physics.SyncTransforms();
            return link;
        }

        protected static void Step(UnitLink boss, float seconds)
        {
            boss.GetComponent<BossSkillDriver>().Step(seconds);
        }

        protected static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
        }

        protected List<UnitLink> AliveNamed(string prefab)
        {
            return spawned.Where(link => link != null && link.Unit != null && link.Unit.State == UnitLifeState.Alive
                                         && link.name.StartsWith(prefab)).ToList();
        }

        protected static EnemyTypeAsset Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>("Assets/Game/Data/Enemies/" + name + ".asset");
        }

        protected GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            objects.Add(gameObject);
            return gameObject;
        }
    }
}
