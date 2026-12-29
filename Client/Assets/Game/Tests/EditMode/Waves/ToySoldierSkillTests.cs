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
using UnityEngine.AI;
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
        public void Boss_Downed_UsesNoSkill()
        {
            var boss = SummonBoss();
            Kill(boss.Unit);
            Step(boss, 60f);

            Assert.That(spawned, Has.Count.EqualTo(1));
        }

        [Test]
        public void MatchOver_UsesNoSkill()
        {
            var boss = SummonBoss();
            var match = matchRunner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));
            match.Tick(0.1f);
            Assert.That(match.State, Is.EqualTo(MatchState.Lost));
            Step(boss, 60f);

            Assert.That(spawned, Has.Count.EqualTo(1));
        }

        // 앞 라운드의 병정이 놓은 북이 남아 있으면 다음 병정도 새로 놓지 않는다.
        [Test]
        public void Drum_LeftByAnotherBoss_BlocksNewOne()
        {
            var first = SummonBoss();
            var drum = PlaceDrum(first);
            Kill(first.Unit);
            var second = Summon("ToySoldierType", 60f);
            Step(second, 20f);
            Assert.That(Alive("boost-drum"), Has.Count.EqualTo(1));

            Kill(drum.GetComponent<UnitLink>().Unit);
            Step(second, 0.1f);
            Assert.That(Alive("boost-drum"), Has.Count.EqualTo(1));
        }

        // 싱글은 체력이 절반이다. 보정은 보스와 같은 길을 쓴다.
        [Test]
        public void Drum_SoloHealthIsHalf()
        {
            var unit = spawner.Summon(Load("BoostDrumType"), Vector3.zero, Quaternion.identity, 0.5f);

            Assert.That(unit.MaxHealth, Is.EqualTo(300));
        }

        [Test]
        public void Drum_FrontBlocked_GoesBesideTheWall()
        {
            var boss = SummonBoss();
            Wall(new Vector3(0f, 1f, 3f), new Vector3(3f, 2f, 2f));
            Step(boss, 5.1f);

            var drum = Alive("boost-drum").Single();
            Assert.That(Physics.OverlapSphere(drum.transform.position + Vector3.up, 0.6f)
                .Any(other => other.name == "Wall"), Is.False);
        }

        [Test]
        public void NoRoomOrNoFloor_WaitsAndTriesAgain()
        {
            var boss = SummonBoss();
            var block = Wall(Vector3.up, new Vector3(40f, 2f, 40f));
            Step(boss, 5.1f);
            Assert.That(Alive("boost-drum"), Is.Empty);

            Object.DestroyImmediate(block);
            var floor = GameObject.Find("Floor");
            floor.SetActive(false);
            Step(boss, 0.6f);
            Assert.That(Alive("boost-drum"), Is.Empty);

            floor.SetActive(true);
            Physics.SyncTransforms();
            Step(boss, 0.6f);
            Assert.That(Alive("boost-drum"), Has.Count.EqualTo(1));
        }

        // NavMesh가 있는 맵: 얇은 난간 너머와 이어지지 않은 위층에는 내려놓지 않는다.
        [Test]
        public void GroundSpots_StayOnConnectedFloor()
        {
            var sources = new List<NavMeshBuildSource>();
            void Box(Vector3 center, Vector3 size)
            {
                Wall(center, size);
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, size = size,
                    transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                });
            }

            Box(new Vector3(500f, -0.5f, 0f), new Vector3(30f, 1f, 30f));
            Box(new Vector3(500f, 1f, 2f), new Vector3(30f, 2f, 0.1f));
            // 왼쪽 위에 낮은 다른 층.
            Box(new Vector3(490f, 2.6f, -5f), new Vector3(14f, 0.2f, 8f));
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(new Vector3(500f, 0f, 0f), new Vector3(60f, 20f, 60f)), Vector3.zero, Quaternion.identity);
            var instance = NavMesh.AddNavMeshData(data);
            try
            {
                var spots = new List<Vector3>();
                GroundSpots.Find(new Vector3(500f, 0f, 0f), Vector3.forward, 2.8f, 0.5f, 1.6f, 10, spots);

                Assert.That(spots, Has.Count.EqualTo(10));
                foreach (var spot in spots)
                {
                    Assert.That(spot.z, Is.LessThan(1.9f));
                    Assert.That(spot.y, Is.LessThan(0.5f));
                }
            }
            finally
            {
                instance.Remove();
                Object.DestroyImmediate(data);
            }
        }

        private GameObject Wall(Vector3 center, Vector3 size)
        {
            var wall = NewObject("Wall");
            wall.AddComponent<BoxCollider>().size = size;
            wall.transform.position = center;
            Physics.SyncTransforms();
            return wall;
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
