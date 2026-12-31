using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Net;
using Game.Pooling;
using Game.Runtime;
using Mirror;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Server.Tests
{
    /// <summary>클라에 보이는 적(#191). 실제 판 계획과 적 프리팹, 풀을 쓴다.</summary>
    public sealed class EnemyReplicasTests
    {
        private const string PlanPath = "Assets/Game/Data/Waves/MatchPlanPlaceholder.asset";
        private const string Type = "potbelly";

        private PoolService pool;
        private EnemyReplicas replicas;

        [SetUp]
        public void SetUp()
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>(PlanPath);
            pool = new GameObject("Pool").AddComponent<PoolService>();
            replicas = new EnemyReplicas(pool, id => plan.TryFindEnemy(id, out var type) ? type : null);
        }

        [TearDown]
        public void TearDown()
        {
            replicas.Clear();
            pool.DespawnAll();
            Object.DestroyImmediate(pool.gameObject);
        }

        [Test]
        public void Spawn_BindsReplicaWithReceivedState_AndDoesNotMoveByItself()
        {
            replicas.Spawn(Data(1, new Vector3(3f, 0f, 4f), health: 70));

            Assert.That(replicas.TryGet(1, out var link), Is.True);
            Assert.That(link.Unit.IsReplica, Is.True);
            Assert.That(link.Unit.Team, Is.EqualTo(Team.Enemy));
            Assert.That(link.Unit.CurrentHealth, Is.EqualTo(70));
            Assert.That(link.transform.position, Is.EqualTo(new Vector3(3f, 0f, 4f)));
            Assert.That(link.GetComponent<UnitMotorDriver>().enabled, Is.False);
        }

        [Test]
        public void SpawnTwice_KeepsOne()
        {
            replicas.Spawn(Data(1, Vector3.zero));
            replicas.Spawn(Data(1, Vector3.zero));

            Assert.That(replicas.Count, Is.EqualTo(1));
        }

        [Test]
        public void UnknownNumber_IsIgnored()
        {
            replicas.ApplyState(9, Alive(10));
            replicas.AddMove(new EnemyMove { Id = 9 }, 1.0, 1.0);
            replicas.Remove(9);
            replicas.Follow(1.0);

            Assert.That(replicas.Count, Is.Zero);
        }

        [Test]
        public void ApplyState_RaisesDamagedThenDowned()
        {
            replicas.Spawn(Data(1, Vector3.zero));
            replicas.TryGet(1, out var link);
            var damaged = 0;
            var downed = 0;
            link.Unit.Damaged += (_, damage) => damaged += damage.Amount;
            link.Unit.Downed += _ => downed++;

            replicas.ApplyState(1, Alive(60));
            replicas.ApplyState(1, new UnitSnapshot(0, 100, UnitLifeState.Downed));

            Assert.That(damaged, Is.EqualTo(100));
            Assert.That(downed, Is.EqualTo(1));
        }

        [Test]
        public void Follow_InterpolatesPositionAndYaw()
        {
            replicas.Spawn(Data(1, Vector3.zero));
            replicas.TryGet(1, out var link);
            replicas.AddMove(new EnemyMove { Id = 1, Position = Vector3.zero, Yaw = 350f }, 1.0, 1.0);
            replicas.AddMove(new EnemyMove { Id = 1, Position = new Vector3(2f, 0f, 0f), Yaw = 10f }, 2.0, 2.0);

            replicas.Follow(1.5);

            Assert.That(link.transform.position.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(Mathf.DeltaAngle(link.transform.eulerAngles.y, 0f), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void Remove_ReturnsToPool_AndReusedBodyIsANewEnemy()
        {
            replicas.Spawn(Data(1, Vector3.zero));
            replicas.TryGet(1, out var first);
            var firstUnit = first.Unit;
            replicas.ApplyState(1, new UnitSnapshot(0, 100, UnitLifeState.Downed));
            replicas.AddMove(new EnemyMove { Id = 1, Position = Vector3.one * 50f }, 1.0, 1.0);
            replicas.Remove(1);

            Assert.That(firstUnit.IsRemoved, Is.True);
            Assert.That(first.gameObject.activeSelf, Is.False);
            Assert.That(first.GetComponent<UnitMotorDriver>().enabled, Is.True);

            replicas.Spawn(Data(2, new Vector3(5f, 0f, 0f)));
            replicas.TryGet(2, out var second);
            replicas.AddMove(new EnemyMove { Id = 1, Position = Vector3.one * 50f }, 2.0, 2.0);
            replicas.Follow(2.0);

            Assert.That(second, Is.SameAs(first));
            Assert.That(second.Unit.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(second.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(second.transform.position, Is.EqualTo(new Vector3(5f, 0f, 0f)));
        }

        // 강화 표시(#354)는 나올 때와 바뀔 때 받은 대로 보이고, 풀에서 다시 나온 적에게 넘어가지 않는다.
        [Test]
        public void Boost_ShowsReceivedFlags_AndReusedBodyStartsWithout()
        {
            var data = Data(1, Vector3.zero);
            data.Boost = EnemyBoostFlags.Speed;
            replicas.Spawn(data);
            replicas.TryGet(1, out var link);
            var speed = link.transform.Find("Speed Aura").gameObject;
            var attack = link.transform.Find("Attack Aura").gameObject;
            Assert.That(speed.activeSelf, Is.True);
            Assert.That(attack.activeSelf, Is.False);

            replicas.ShowBoost(1, EnemyBoostFlags.Attack);
            replicas.ShowBoost(9, EnemyBoostFlags.Speed);
            Assert.That(speed.activeSelf, Is.False);
            Assert.That(attack.activeSelf, Is.True);

            replicas.Remove(1);
            replicas.Spawn(Data(2, Vector3.zero));
            replicas.TryGet(2, out var reused);
            Assert.That(reused, Is.SameAs(link));
            Assert.That(speed.activeSelf || attack.activeSelf, Is.False);
        }

        [Test]
        public void TryGetId_FollowsTheEnemy_NotTheReusedBody()
        {
            replicas.Spawn(Data(1, Vector3.zero));
            replicas.Spawn(Data(2, Vector3.one));
            replicas.TryGet(1, out var first);
            replicas.TryGet(2, out var second);

            Assert.That(replicas.TryGetId(first, out var id), Is.True);
            Assert.That(id, Is.EqualTo(1));
            Assert.That(replicas.TryGetId(second, out id), Is.True);
            Assert.That(id, Is.EqualTo(2));

            replicas.Remove(1);
            Assert.That(replicas.TryGetId(first, out _), Is.False);
            Assert.That(replicas.TryGetId(null, out _), Is.False);

            replicas.Spawn(Data(3, Vector3.zero));
            replicas.TryGet(3, out var reused);
            Assert.That(reused, Is.SameAs(first));
            Assert.That(replicas.TryGetId(first, out id), Is.True);
            Assert.That(id, Is.EqualTo(3));
        }

        [Test]
        public void Throw_FliesTheSameProjectile_AndDisappearsWhenTheMatchEnds()
        {
            var playing = true;
            var attack = new EnemyAttackView
            {
                Kind = EnemyAttackKind.Throw, From = Vector3.up, To = Vector3.forward * 8f, FlightTime = 0.8f,
            };
            replicas.Throw("lanky", attack, () => playing);

            var projectile = Object.FindAnyObjectByType<EnemyProjectile>();
            Assert.That(projectile, Is.Not.Null);
            Assert.That(projectile.transform.position, Is.EqualTo(Vector3.up));

            playing = false;
            projectile.Step(0.1f);
            Assert.That(projectile.gameObject.activeInHierarchy, Is.False);
        }

        [Test]
        public void LandThrow_EndsOnlyThatThrow_AndIgnoresUnknownOnes()
        {
            var attack = new EnemyAttackView
            {
                Kind = EnemyAttackKind.Throw, From = Vector3.up, To = Vector3.forward * 8f, FlightTime = 0.8f, ThrowId = 1,
            };
            replicas.Throw("lanky", attack, () => true);
            var first = Object.FindAnyObjectByType<EnemyProjectile>();
            attack.ThrowId = 2;
            replicas.Throw("lanky", attack, () => true);

            replicas.LandThrow(3, Vector3.zero);
            Assert.That(first.VisualThrowId, Is.EqualTo(1));

            replicas.LandThrow(1, Vector3.forward);
            Assert.That(first.gameObject.activeInHierarchy, Is.False);
            var second = Object.FindAnyObjectByType<EnemyProjectile>();
            Assert.That(second.VisualThrowId, Is.EqualTo(2));

            // 같은 오브젝트가 다른 투척으로 다시 나와도 끝난 투척의 알림이 건드리지 않는다.
            attack.ThrowId = 4;
            replicas.Throw("lanky", attack, () => true);
            Assert.That(first.VisualThrowId, Is.EqualTo(4));
            replicas.LandThrow(1, Vector3.zero);
            Assert.That(first.gameObject.activeInHierarchy, Is.True);
        }

        [Test]
        public void AttacksOfUnknownEnemies_AreIgnored()
        {
            replicas.ShowAttack(9, new EnemyAttackView { Kind = EnemyAttackKind.Melee });
            replicas.Throw(Type, new EnemyAttackView { Kind = EnemyAttackKind.Throw }, () => true);

            Assert.That(Object.FindAnyObjectByType<EnemyProjectile>(), Is.Null);
        }

        [Test]
        public void EnemyMove_WriteThenRead_KeepsValues_InDeclaredSize()
        {
            var writer = new NetworkWriter();
            new EnemyMove { Id = 70000, Position = new Vector3(1.5f, -2f, 300f), Yaw = 359.999f }.Write(writer);
            Assert.That(writer.Position, Is.EqualTo(EnemyMove.Size));

            var read = EnemyMove.Read(new NetworkReader(writer.ToArraySegment()));

            Assert.That(read.Id, Is.EqualTo(70000));
            Assert.That(read.Position, Is.EqualTo(new Vector3(1.5f, -2f, 300f)));
            Assert.That(Mathf.DeltaAngle(read.Yaw, 0f), Is.EqualTo(0f).Within(0.01f));
        }

        private static EnemySpawnData Data(uint id, Vector3 position, int health = 100)
        {
            return new EnemySpawnData { Id = id, Type = Type, Position = position, Unit = Alive(health) };
        }

        private static UnitSnapshot Alive(int health)
        {
            return new UnitSnapshot(health, 100, UnitLifeState.Alive);
        }
    }
}
