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

        /// <summary>AddPlayer로 만든 플레이어가 밀린 기록.</summary>
        protected readonly List<(Vector3 Displacement, float Duration)> pulls = new List<(Vector3, float)>();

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
            pulls.Clear();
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

        /// <summary>기절시키거나(보스는 아직 면역이라 값을 직접 넣는다) 붙잡는다. 돌려주는 것을 부르면 풀린다.</summary>
        protected static System.Action Disable(Unit unit, bool stunned)
        {
            if (!stunned)
            {
                return unit.Hold().End;
            }

            var remaining = typeof(Unit).GetProperty(nameof(Unit.StunRemaining));
            remaining.SetValue(unit, 100f);
            return () => remaining.SetValue(unit, 0f);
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

        // 다른 PC가 옮기는 플레이어. 끌기는 그 PC에 넘기는 값(KnockedBack)으로 본다.
        protected UnitLink AddPlayer(Vector3 position)
        {
            var body = NewObject("Player");
            body.transform.position = position;
            var controller = body.AddComponent<CharacterController>();
            controller.center = Vector3.up * 0.9f;
            controller.height = 1.8f;
            controller.radius = 0.35f;
            var motor = body.AddComponent<UnitMotorDriver>();
            motor.MovedRemotely = true;
            motor.KnockedBack += (displacement, duration) => pulls.Add((displacement, duration));
            var link = body.AddComponent<UnitLink>();
            link.Bind(context.Registry.Create(new UnitDefinition(250, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Player, position.ToNumerics()));
            // 에디트 모드에서는 바꾼 몸 크기가 물리에 바로 들어가지 않는다.
            controller.enabled = false;
            controller.enabled = true;
            Physics.SyncTransforms();
            return link;
        }

        protected static void Move(UnitLink link, Vector3 position)
        {
            link.transform.position = position;
            Physics.SyncTransforms();
        }

        // 판의 기본 플레이어는 오브젝트가 없다. 무작위 대상에 섞이지 않게 멀리 둔다.
        protected void MoveDefaultPlayerAway()
        {
            matchRunner.Player.Position = new System.Numerics.Vector3(1000f, 0f, 0f);
        }
    }
}
