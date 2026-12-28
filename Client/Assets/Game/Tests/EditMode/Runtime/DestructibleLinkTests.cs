using System.Collections.Generic;
using Game.Core;
using Game.Data;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class DestructibleLinkTests
    {
        private readonly List<Object> assets = new List<Object>();
        private FeedbackTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            foreach (var asset in assets)
            {
                Object.DestroyImmediate(asset);
            }

            assets.Clear();
        }

        [Test]
        public void Broken_DisablesOwnAndChildCollidersAndRenderers_NewBindEnablesThem()
        {
            var link = CreateCrate(out var collider, out var renderer, out var childCollider);
            var crate = new Destructible(50);
            link.Bind(crate);
            Assert.That(collider.enabled && renderer.enabled && childCollider.enabled, Is.True);

            crate.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));

            Assert.That(collider.enabled, Is.False);
            Assert.That(renderer.enabled, Is.False);
            Assert.That(childCollider.enabled, Is.False);

            link.Bind(new Destructible(50));

            Assert.That(collider.enabled, Is.True);
            Assert.That(renderer.enabled, Is.True);
            Assert.That(childCollider.enabled, Is.True);
        }

        [Test]
        public void ChargeBreak_DisablesCollidersWithinTheSameCall()
        {
            var link = CreateCrate(out var collider, out _, out _);
            link.ResetNew();

            Assert.That(new ChargeBreaker(() => true, _ => { }).TryBreak(link.Destructible, 0f), Is.True);

            Assert.That(collider.enabled, Is.False);
        }

        // ---- 클라 쪽(#200) ----

        private DestructibleLink CreateReplica(int max, int health, out BoxCollider collider, out List<string> events)
        {
            var link = CreateCrate(out collider, out _, out _);
            var log = new List<string>();
            events = log;
            link.Bound += bound =>
            {
                log.Add("Bound");
                bound.View.Damaged += () => log.Add("Damaged");
                bound.View.Broken += () => log.Add("Broken");
            };
            link.BindReplica(max, health);
            return link;
        }

        [Test]
        public void Replica_BindsAlreadyDamagedOrBroken_WithoutEvents()
        {
            var damaged = CreateReplica(50, 30, out var damagedCollider, out var damagedEvents);
            Assert.That(damaged.Destructible.CurrentHealth, Is.EqualTo(30));
            Assert.That(damagedCollider.enabled, Is.True);
            Assert.That(damagedEvents, Is.EqualTo(new[] { "Bound" }));

            var broken = CreateReplica(50, 0, out var brokenCollider, out var brokenEvents);
            Assert.That(broken.Destructible.IsBroken, Is.True);
            Assert.That(brokenCollider.enabled, Is.False);
            Assert.That(brokenEvents, Is.EqualTo(new[] { "Bound" }));
        }

        [Test]
        public void Replica_DamagedThenBroken_RaisesEachOnce_AndNeverRespawnsByItself()
        {
            var link = CreateReplica(50, 50, out var collider, out var events);
            link.ApplyHealth(20);
            link.ApplyHealth(0);
            link.ApplyBroken();
            Assert.That(events, Is.EqualTo(new[] { "Bound", "Damaged", "Damaged", "Broken" }));

            link.Tick(100f);
            Assert.That(link.IsRespawnPending, Is.False);
            Assert.That(collider.enabled, Is.False);

            link.BindReplica(50, 50);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void Replica_PredictedBreak_IsShownOnce_WhenTheServerAgrees()
        {
            var link = CreateReplica(50, 50, out var collider, out var events);
            link.PredictBreak();
            Assert.That(collider.enabled, Is.False);

            link.ApplyBroken();
            link.SettlePrediction();
            Assert.That(collider.enabled, Is.False);
            Assert.That(events, Is.EqualTo(new[] { "Bound", "Broken" }));
        }

        [Test]
        public void Replica_PredictedBreak_ComesBackWithTheServersHealth_WhenRefused()
        {
            var link = CreateReplica(50, 50, out var collider, out _);
            link.PredictBreak();
            link.ApplyHealth(20);
            link.SettlePrediction();
            Assert.That(link.Destructible.CurrentHealth, Is.EqualTo(20));
            Assert.That(collider.enabled, Is.True);

            // 앞서 부수지 않았으면 아무 일도 하지 않는다.
            var same = link.Destructible;
            link.SettlePrediction();
            Assert.That(link.Destructible, Is.SameAs(same));
        }

        [Test]
        public void Replica_ReappearsAroundAUnit_TurnsCollidersOnAfterItLeaves()
        {
            var link = CreateReplica(50, 0, out var collider, out _);
            var occupied = true;
            link.OccupancyOverride = _ => occupied;
            link.BindReplica(50, 50);
            link.Tick(0.1f);
            Assert.That(collider.enabled, Is.False);

            occupied = false;
            link.Tick(0.1f);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void Server_PredictAndSettle_DoNothing()
        {
            var link = CreateCrate(out var collider, out _, out _);
            link.ResetNew();
            link.PredictBreak();
            link.SettlePrediction();
            Assert.That(link.Destructible.IsBroken, Is.False);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void OldDestructibleBrokenAfterRebind_DoesNothing()
        {
            var link = CreateCrate(out var collider, out _, out _);
            var old = new Destructible(50);
            link.Bind(old);
            link.Bind(new Destructible(50));

            old.Break();

            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void BindAlreadyBroken_DisablesParts()
        {
            var link = CreateCrate(out var collider, out var renderer, out _);
            var broken = new Destructible(50);
            broken.Break();

            link.Bind(broken);

            Assert.That(collider.enabled || renderer.enabled, Is.False);
        }

        [Test]
        public void ResetNew_UsesInspectorHealth()
        {
            var link = CreateCrate(out _, out _, out _);
            FeedbackTestObjects.Set(link, "maxHealth", 70);

            link.ResetNew();

            Assert.That(link.Destructible.MaxHealth, Is.EqualTo(70));
            Assert.That(link.Damageable, Is.SameAs(link.Destructible));
        }

        [Test]
        public void ChildCollider_FindsDestructibleAsDamageable()
        {
            var link = CreateCrate(out _, out _, out var childCollider);
            link.ResetNew();

            Assert.That(UnitLink.TryGetDamageable(childCollider, out var damageable), Is.True);
            Assert.That(damageable, Is.SameAs(link.Destructible));
            Assert.That(damageable.Team, Is.EqualTo(Team.Environment));
        }

        [Test]
        public void BoundAndUnbound_Events()
        {
            var link = CreateCrate(out var collider, out _, out _);
            var events = new List<string>();
            link.Bound += l => events.Add("Bound " + (l.Destructible != null));
            link.Unbound += l => events.Add("Unbound " + (l.Destructible != null));

            link.Unbind();
            link.ResetNew();
            link.ResetNew();
            link.Destructible.Break();
            link.Unbind();
            link.Unbind();

            Assert.That(events, Is.EqualTo(new[] { "Bound True", "Bound True", "Unbound False" }));
            Assert.That(collider.enabled, Is.True);
        }

        // ---- 재생성 (#97) ----

        [Test]
        public void Broken_RespawnsAfterDelay_AtSamePlace_WithFullHealth()
        {
            var link = CreateCrate(out var collider, out var renderer, out _);
            link.transform.position = new Vector3(2f, 0.5f, -3f);
            link.ResetNew();
            var first = link.Destructible;
            first.TakeDamage(new DamageInfo(20, DamageKind.NormalAttack));
            first.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack));
            Assert.That(first.IsBroken, Is.True);
            Assert.That(link.IsRespawnPending, Is.True);
            Assert.That(link.RespawnRemaining, Is.EqualTo(DestructibleLink.DefaultRespawnDelay));

            link.Tick(4f);

            Assert.That(link.Destructible, Is.SameAs(first));
            Assert.That(link.RespawnRemaining, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(collider.enabled || renderer.enabled, Is.False);

            link.Tick(1f);

            Assert.That(link.Destructible, Is.Not.SameAs(first));
            Assert.That(link.Destructible.IsBroken, Is.False);
            Assert.That(link.Destructible.CurrentHealth, Is.EqualTo(50));
            Assert.That(link.Destructible.MaxHealth, Is.EqualTo(50));
            Assert.That(link.IsRespawnPending, Is.False);
            Assert.That(link.RespawnRemaining, Is.Zero);
            Assert.That(collider.enabled && renderer.enabled, Is.True);
            Assert.That(link.transform.position, Is.EqualTo(new Vector3(2f, 0.5f, -3f)));
        }

        [Test]
        public void DefinitionAsset_GivesHealthAndRespawnDelay()
        {
            var link = CreateCrate(out _, out _, out _);
            FeedbackTestObjects.Set(link, "definition", CreateDefinition(100, 2f));
            FeedbackTestObjects.Set(link, "maxHealth", 70);

            link.ResetNew();
            Assert.That(link.Destructible.MaxHealth, Is.EqualTo(100));
            link.Destructible.Break();
            Assert.That(link.RespawnRemaining, Is.EqualTo(2f));

            link.Tick(1.5f);
            Assert.That(link.Destructible.IsBroken, Is.True);

            link.Tick(0.5f);
            Assert.That(link.Destructible.IsBroken, Is.False);
            Assert.That(link.Destructible.CurrentHealth, Is.EqualTo(100));
        }

        [Test]
        public void Occupied_WaitsUntilVacated_ThenRespawns()
        {
            var link = CreateCrate(out var collider, out _, out _);
            var occupied = true;
            var checks = 0;
            link.OccupancyOverride = _ =>
            {
                checks++;
                return occupied;
            };
            link.ResetNew();
            var first = link.Destructible;
            first.Break();

            link.Tick(4.5f);
            Assert.That(checks, Is.Zero, "다 세기 전에는 자리를 살피지 않는다");

            link.Tick(0.5f);
            link.Tick(10f);

            Assert.That(checks, Is.EqualTo(2));
            Assert.That(link.Destructible, Is.SameAs(first));
            Assert.That(link.IsRespawnPending, Is.True);
            Assert.That(link.RespawnRemaining, Is.Zero);
            Assert.That(collider.enabled, Is.False);

            occupied = false;
            link.Tick(0.02f);

            Assert.That(link.Destructible, Is.Not.SameAs(first));
            Assert.That(link.Destructible.CurrentHealth, Is.EqualTo(link.Destructible.MaxHealth));
            Assert.That(link.IsRespawnPending, Is.False);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void ResetNew_CancelsPendingRespawn()
        {
            var link = CreateCrate(out _, out _, out _);
            var bound = 0;
            link.Bound += _ => bound++;
            link.ResetNew();
            link.Destructible.Break();
            link.Tick(3f);

            link.ResetNew();
            var fresh = link.Destructible;
            Assert.That(link.IsRespawnPending, Is.False);

            link.Tick(10f);

            Assert.That(link.Destructible, Is.SameAs(fresh));
            Assert.That(bound, Is.EqualTo(2));
        }

        [Test]
        public void Unbind_CancelsPendingRespawn()
        {
            var link = CreateCrate(out _, out _, out _);
            link.ResetNew();
            link.Destructible.Break();

            link.Unbind();
            link.Tick(10f);

            Assert.That(link.Destructible, Is.Null);
            Assert.That(link.IsRespawnPending, Is.False);
        }

        [Test]
        public void BrokenAgainAfterRespawn_RespawnsAgain()
        {
            var link = CreateCrate(out var collider, out _, out _);
            link.ResetNew();
            link.Destructible.Break();
            link.Tick(5f);
            var second = link.Destructible;
            Assert.That(second.IsBroken, Is.False);

            second.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));
            Assert.That(link.IsRespawnPending, Is.True);
            Assert.That(collider.enabled, Is.False);
            link.Tick(5f);

            Assert.That(link.Destructible, Is.Not.SameAs(second));
            Assert.That(link.Destructible.IsBroken, Is.False);
            Assert.That(collider.enabled, Is.True);
        }

        [Test]
        public void OldDestructibleBrokenAfterRebind_DoesNotStartRespawn()
        {
            var link = CreateCrate(out _, out _, out _);
            var old = new Destructible(50);
            link.Bind(old);
            var current = new Destructible(50);
            link.Bind(current);

            old.Break();
            link.Tick(10f);

            Assert.That(link.IsRespawnPending, Is.False);
            Assert.That(link.Destructible, Is.SameAs(current));
        }

        [Test]
        public void BindAlreadyBroken_DoesNotStartRespawn()
        {
            var link = CreateCrate(out _, out _, out _);
            var broken = new Destructible(50);
            broken.Break();

            link.Bind(broken);
            link.Tick(10f);

            Assert.That(link.IsRespawnPending, Is.False);
            Assert.That(link.Destructible, Is.SameAs(broken));
        }

        [Test]
        public void IsOccupiedByUnit_BoundUnitBodyInsideDisabledCollider_ElseNot()
        {
            var link = CreateCrate(out var collider, out _, out _);
            collider.size = new Vector3(1f, 1f, 1f);
            link.transform.position = new Vector3(20f, 0.5f, 20f);
            link.ResetNew();
            link.Destructible.Break();
            Assert.That(collider.enabled, Is.False);

            var registry = new UnitRegistry();
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player,
                System.Numerics.Vector3.Zero);
            var body = objects.NewGameObject("Body");
            var controller = body.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            var unitLink = body.AddComponent<UnitLink>();

            // 연결되지 않은 몸은 유닛이 아니다.
            body.transform.position = new Vector3(20.3f, 0f, 20f);
            Physics.SyncTransforms();
            Assert.That(link.IsOccupiedByUnit(), Is.False);

            unitLink.Bind(unit);
            Physics.SyncTransforms();
            Assert.That(link.IsOccupiedByUnit(), Is.True);

            // 비켜나면 비었다. 기다리던 재생성이 바로 된다.
            body.transform.position = new Vector3(22f, 0f, 20f);
            Physics.SyncTransforms();
            Assert.That(link.IsOccupiedByUnit(), Is.False);

            // 유닛이 아닌 콜라이더와 트리거는 막지 않는다.
            var wall = objects.NewGameObject("Wall");
            wall.transform.position = new Vector3(20f, 0.5f, 20f);
            wall.AddComponent<BoxCollider>();
            var trigger = objects.NewGameObject("Trigger");
            trigger.transform.SetParent(body.transform, false);
            trigger.transform.position = new Vector3(20f, 0.5f, 20f);
            trigger.AddComponent<SphereCollider>().isTrigger = true;
            Physics.SyncTransforms();
            Assert.That(link.IsOccupiedByUnit(), Is.False);

            link.Tick(5f);
            Assert.That(link.Destructible.IsBroken, Is.False);
        }

        [Test]
        public void Respawn_BlockedByRealUnitBody_UntilItMovesAway()
        {
            var link = CreateCrate(out _, out _, out _);
            link.transform.position = new Vector3(-20f, 0.5f, 20f);
            link.ResetNew();
            var registry = new UnitRegistry();
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                System.Numerics.Vector3.Zero);
            var body = objects.NewGameObject("Enemy");
            var capsule = body.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            body.AddComponent<UnitLink>().Bind(unit);
            body.transform.position = new Vector3(-20f, 0f, 20.6f);
            Physics.SyncTransforms();

            link.Destructible.Break();
            link.Tick(6f);
            Assert.That(link.Destructible.IsBroken, Is.True);

            body.transform.position = new Vector3(-20f, 0f, 23f);
            Physics.SyncTransforms();
            link.Tick(0.1f);

            Assert.That(link.Destructible.IsBroken, Is.False);
        }

        private DestructibleDefinitionAsset CreateDefinition(int health, float respawnDelay)
        {
            var asset = ScriptableObject.CreateInstance<DestructibleDefinitionAsset>();
            assets.Add(asset);
            FeedbackTestObjects.Set(asset, "maxHealth", health);
            FeedbackTestObjects.Set(asset, "respawnDelay", respawnDelay);
            return asset;
        }

        private DestructibleLink CreateCrate(out BoxCollider collider, out MeshRenderer renderer,
            out Collider childCollider)
        {
            var gameObject = objects.NewGameObject("Crate");
            collider = gameObject.AddComponent<BoxCollider>();
            renderer = gameObject.AddComponent<MeshRenderer>();
            var child = objects.NewGameObject("Part");
            child.transform.SetParent(gameObject.transform, false);
            childCollider = child.AddComponent<SphereCollider>();
            return gameObject.AddComponent<DestructibleLink>();
        }
    }
}
