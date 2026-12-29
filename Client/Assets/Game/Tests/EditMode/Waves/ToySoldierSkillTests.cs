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
    /// <summary>
    /// 장난감 병정의 북 소환과 병정 집결(#354)을 실제 에셋과 프리팹으로 확인한다. 판 계획이 없는 판이라 인원 보정은 1(3명)이다.
    /// 에디트 모드에서는 Update가 돌지 않아 시간을 직접 흘린다.
    /// </summary>
    public class ToySoldierSkillTests
    {
        private readonly List<Object> objects = new List<Object>();
        private readonly List<UnitLink> spawned = new List<UnitLink>();
        private MatchRunner matchRunner;
        private WaveSpawner spawner;
        private EnemyContext context;

        [SetUp]
        public void SetUp()
        {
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

        [Test]
        public void Drum_PlacedAfterFiveSeconds_BoostsMobsButNotBossOrDrum()
        {
            var potbelly = Summon("PotbellyType", 30f);
            var lanky = Summon("LankyType", 34f);
            var boss = SummonBoss();

            Step(boss, 4.9f);
            Assert.That(Alive("boost-drum"), Is.Empty);
            Step(boss, 0.2f);
            var drum = Alive("boost-drum").Single();
            Assert.That(drum.Unit.MaxHealth, Is.EqualTo(600));
            Assert.That(Vector3.Distance(drum.transform.position, boss.transform.position), Is.EqualTo(2.5f).Within(0.01f));

            drum.GetComponent<BoostDrum>().Step(0.1f);
            foreach (var mob in new[] { potbelly, lanky })
            {
                Assert.That(mob.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(1.3f));
                Assert.That(mob.GetComponent<EnemyBoostBody>().Flags,
                    Is.EqualTo(EnemyBoostFlags.Speed | EnemyBoostFlags.Attack));
                Assert.That(mob.transform.Find("Speed Aura").gameObject.activeSelf, Is.True);
                Assert.That(mob.transform.Find("Attack Aura").gameObject.activeSelf, Is.True);
            }

            Assert.That(boss.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(boss.GetComponent<EnemyBoostBody>(), Is.Null);
            Assert.That(drum.GetComponent<EnemyBoostBody>(), Is.Null);
        }

        [Test]
        public void Drum_BoostedPotbellyHitsGateFor18()
        {
            var potbelly = Summon("PotbellyType", 30f);
            var gate = new Gate(Team.Player, 1000);
            var brain = potbelly.GetComponent<GateAttackerDriver>().Brain;
            brain.Tick(0.1f, 1f, gate);
            brain.Tick(1.5f, 1f, gate);
            Assert.That(gate.CurrentDurability, Is.EqualTo(985));

            var drum = PlaceDrum(SummonBoss());
            drum.Step(0.1f);
            brain.Tick(2f, 1f, gate);
            Assert.That(gate.CurrentDurability, Is.EqualTo(985 - 18));
        }

        // 북이 부서지면 다시 걸지 않고, 걸려 있던 시간(속도 10초, 공격 8초)만 채우고 끝난다.
        [Test]
        public void Drum_ReappliesEveryTenSeconds_BrokenDrumLetsBoostRunOut()
        {
            var body = Summon("PotbellyType", 30f).GetComponent<EnemyBoostBody>();
            var drum = PlaceDrum(SummonBoss());
            drum.Step(0.1f);
            body.Step(9f);
            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.Speed));
            drum.Step(10f);
            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.Speed | EnemyBoostFlags.Attack));

            Kill(drum.GetComponent<UnitLink>().Unit);
            drum.Step(20f);
            body.Step(7.9f);
            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.Speed | EnemyBoostFlags.Attack));
            body.Step(0.2f);
            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.Speed));
            body.Step(2f);
            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.None));
            Assert.That(body.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(body.transform.Find("Speed Aura").gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Boost_EndsWhenEnemyDowned()
        {
            var link = Summon("PotbellyType", 30f);
            var body = link.GetComponent<EnemyBoostBody>();
            PlaceDrum(SummonBoss()).Step(0.1f);

            Kill(link.Unit);
            body.Step(0.1f);

            Assert.That(body.Flags, Is.EqualTo(EnemyBoostFlags.None));
        }

        [Test]
        public void Drum_OnlyOneAtATime_NextAfterItBreaks()
        {
            var boss = SummonBoss();
            var drum = PlaceDrum(boss);

            // 궁극기(45초)보다 짧게 흘려 북만 본다.
            Step(boss, 30f);
            Assert.That(Alive("boost-drum"), Has.Count.EqualTo(1));

            Kill(drum.GetComponent<UnitLink>().Unit);
            Step(boss, 0.1f);
            Assert.That(Alive("boost-drum"), Has.Count.EqualTo(1));
        }

        [Test]
        public void Soldiers_TenAroundBoss_WithPotbellyHealth_ApartFromEachOther()
        {
            var boss = SummonBoss();
            boss.GetComponent<BossSkillDriver>().Clock.Use(BossSkillKind.Skill);
            Step(boss, 44.9f);
            Assert.That(Alive("soldier-potbelly"), Is.Empty);
            Step(boss, 0.2f);

            var soldiers = Alive("soldier-potbelly");
            Assert.That(soldiers, Has.Count.EqualTo(10));
            foreach (var soldier in soldiers)
            {
                Assert.That(soldier.Unit.MaxHealth, Is.EqualTo(150));
                Assert.That(soldier.GetComponent<GateAttackerDriver>().Brain, Is.Not.Null);
                Assert.That(soldier.GetComponent<EnemyBoostBody>(), Is.Not.Null);
                Assert.That(soldiers.Where(other => other != soldier).Min(other =>
                    Vector3.Distance(other.transform.position, soldier.transform.position)), Is.GreaterThan(1.3f));
            }
        }

        [Test]
        public void Soldiers_StayWithinThirtyAliveEnemies_AndWaitForRoom()
        {
            var boss = SummonBoss();
            boss.GetComponent<BossSkillDriver>().Clock.Use(BossSkillKind.Skill);
            var mobs = new List<UnitLink>();
            for (var index = 0; index < 29; index++)
            {
                mobs.Add(Summon("PotbellyType", 40f + index * 3f));
            }

            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(30));
            Kill(mobs[0].Unit);
            Kill(mobs[1].Unit);
            Kill(mobs[2].Unit);
            // 남은 자리 3개만 채운다.
            boss.GetComponent<BossSkillDriver>().Clock.Tick(46f);
            boss.GetComponent<BossSkillDriver>().Clock.Use(BossSkillKind.Skill);
            Step(boss, 0.1f);

            Assert.That(Alive("soldier-potbelly"), Has.Count.EqualTo(3));
            Assert.That(spawner.AliveEnemyCount, Is.EqualTo(30));
        }

        [Test]
        public void Boss_DownedOrMatchOver_UsesNoSkill()
        {
            var boss = SummonBoss();
            Kill(boss.Unit);
            Step(boss, 60f);

            Assert.That(spawned, Has.Count.EqualTo(1));
        }

        // 클라는 받은 적 종류를 판 계획에서 찾는다. 보스가 부르는 적도 찾아야 화면에 나온다.
        [Test]
        public void MatchPlan_FindsSummonedTypes()
        {
            var plans = AssetDatabase.FindAssets("t:MatchPlanAsset", new[] { "Assets/Game/Data" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(plan => plan.TryFindEnemy("toy-soldier", out _)).ToList();

            Assert.That(plans, Is.Not.Empty);
            foreach (var plan in plans)
            {
                Assert.That(plan.TryFindEnemy("boost-drum", out var drum), Is.True, plan.name);
                Assert.That(drum, Is.SameAs(Load("BoostDrumType")));
                Assert.That(plan.TryFindEnemy("soldier-potbelly", out var soldier), Is.True, plan.name);
                Assert.That(soldier, Is.SameAs(Load("SoldierPotbellyType")));
                Assert.That(plan.TryFindEnemy("nobody", out var none), Is.False);
                Assert.That(none, Is.Null);
            }
        }

        private UnitLink SummonBoss()
        {
            return Summon("ToySoldierType", 0f);
        }

        private UnitLink Summon(string type, float x)
        {
            var unit = spawner.Summon(Load(type), new Vector3(x, 0f, 0f), Quaternion.identity);
            Assert.That(unit, Is.Not.Null, type);
            Assert.That(UnitLink.TryFind(unit, out var link), Is.True);
            Physics.SyncTransforms();
            return link;
        }

        private BoostDrum PlaceDrum(UnitLink boss)
        {
            Step(boss, 5.1f);
            return Alive("boost-drum").Single().GetComponent<BoostDrum>();
        }

        private static void Step(UnitLink boss, float seconds)
        {
            boss.GetComponent<BossSkillDriver>().Step(seconds);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
        }

        private List<UnitLink> Alive(string id)
        {
            var prefab = id == "boost-drum" ? "BoostDrum" : "SoldierPotbelly";
            return spawned.Where(link => link != null && link.Unit != null && link.Unit.State == UnitLifeState.Alive
                                         && link.name.StartsWith(prefab)).ToList();
        }

        private static EnemyTypeAsset Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>("Assets/Game/Data/Enemies/" + name + ".asset");
        }

        private GameObject NewObject(string name)
        {
            var gameObject = new GameObject(name);
            objects.Add(gameObject);
            return gameObject;
        }
    }
}
