using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake·Update가 불리지 않아 PlayerWeapon이 쏘지 않는다. Shot 처리(OnShot)와 UpdatePersistent를 직접 부른다.
    public class PlayerWeaponFeedbackTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private AttackDefinition rifle;
        private PlayerWeapon weapon;
        private PlayerWeaponFeedback feedback;
        private Transform muzzle;
        private Transform weaponModel;
        private Transform screen;
        private Unit owner;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            rifle = new AttackDefinition(10, 0.1f, 60f, 30, 2f);

            var player = objects.NewGameObject("Player");
            weapon = player.AddComponent<PlayerWeapon>();
            feedback = player.AddComponent<PlayerWeaponFeedback>();
            screen = new GameObject("Camera").transform;
            screen.SetParent(player.transform);
            screen.localPosition = new Vector3(0f, 1.6f, 0f);
            weaponModel = new GameObject("WeaponModel").transform;
            weaponModel.SetParent(screen, false);
            weaponModel.localPosition = new Vector3(0.25f, -0.2f, 0.5f);
            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(weaponModel, false);
            muzzle.localPosition = new Vector3(0f, 0f, 0.3f);
            FeedbackTestObjects.Set(feedback, "muzzle", muzzle);
            FeedbackTestObjects.Set(feedback, "weaponAnchor", weaponModel);
            FeedbackTestObjects.Set(feedback, "screenAnchor", screen);
            FeedbackTestObjects.Set(feedback, "missTracerLength", 50f);

            owner = CreateUnit(Team.Player);
            player.GetComponent<UnitLink>().Bind(owner);
            feedback.Initialize();
            weapon.SetAttack(new Attack(owner, rifle));
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Shot_Miss_SpawnsMuzzleFlashOnMuzzle_AndTracerToRayEnd()
        {
            var flashPrefab = objects.NewPrefab("Flash");
            var tracerPrefab = objects.NewPrefab("Tracer");
            tracerPrefab.AddComponent<FeedbackLine>();
            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", flashPrefab);
            FeedbackTestObjects.Set(feedback, "tracerPrefab", tracerPrefab);

            feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, null, null, 0f, null));

            var flash = FeedbackTestObjects.SingleInstanceOf(flashPrefab);
            Assert.That(flash, Is.Not.Null);
            Assert.That(flash.transform.parent, Is.SameAs(muzzle));
            var tracer = FeedbackTestObjects.SingleInstanceOf(tracerPrefab);
            Assert.That(tracer, Is.Not.Null);
            Assert.That(tracer.transform.parent, Is.Null, "궤적은 월드에 띄운다");
            var line = tracer.GetComponent<LineRenderer>();
            Assert.That(line.positionCount, Is.EqualTo(2));
            Assert.That(Vector3.Distance(line.GetPosition(0), muzzle.position), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(line.GetPosition(1), screen.position + Vector3.forward * 50f),
                Is.LessThan(1e-3f));
        }

        [Test]
        public void Shot_NoCamera_SpawnsFlashButNoTracer()
        {
            var flashPrefab = objects.NewPrefab("Flash");
            var tracerPrefab = objects.NewPrefab("Tracer");
            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", flashPrefab);
            FeedbackTestObjects.Set(feedback, "tracerPrefab", tracerPrefab);

            feedback.OnShot(weapon, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));

            Assert.That(FeedbackTestObjects.InstancesOf(flashPrefab), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(tracerPrefab), Is.Empty);
        }

        [Test]
        public void Shot_HitWall_SpawnsImpactFacingBackAlongRay_AndTracerEndsAtHit()
        {
            var impactPrefab = objects.NewPrefab("Impact");
            var damagePrefab = objects.NewPrefab("ImpactDamage");
            var tracerPrefab = objects.NewPrefab("Tracer");
            tracerPrefab.AddComponent<FeedbackLine>();
            FeedbackTestObjects.Set(feedback, "impactPrefab", impactPrefab);
            FeedbackTestObjects.Set(feedback, "impactDamagePrefab", damagePrefab);
            FeedbackTestObjects.Set(feedback, "tracerPrefab", tracerPrefab);
            var point = new Vector3(0f, 1.6f, 10f);

            feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, point, null, 10f, null));

            var impact = FeedbackTestObjects.SingleInstanceOf(impactPrefab);
            Assert.That(impact, Is.Not.Null);
            Assert.That(impact.transform.parent, Is.Null);
            Assert.That(Vector3.Distance(impact.transform.position, point), Is.LessThan(1e-4f));
            Assert.That(Vector3.Dot(impact.transform.forward, Vector3.back), Is.GreaterThan(0.999f));
            Assert.That(FeedbackTestObjects.InstancesOf(damagePrefab), Is.Empty);
            var line = FeedbackTestObjects.SingleInstanceOf(tracerPrefab).GetComponent<LineRenderer>();
            Assert.That(Vector3.Distance(line.GetPosition(1), point), Is.LessThan(1e-4f));
        }

        [Test]
        public void Shot_Applied_SpawnsDamageImpact_AndHitMarkerOnScreen()
        {
            var impactPrefab = objects.NewPrefab("Impact");
            var damagePrefab = objects.NewPrefab("ImpactDamage");
            var noDamagePrefab = objects.NewPrefab("ImpactNoDamage");
            var markerPrefab = objects.NewPrefab("HitMarker");
            SetImpactSlots(impactPrefab, damagePrefab, noDamagePrefab, markerPrefab);

            feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, new Vector3(0f, 1.6f, 5f), null, 5f,
                AttackHitResult.Applied));

            Assert.That(FeedbackTestObjects.InstancesOf(damagePrefab), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(impactPrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(noDamagePrefab), Is.Empty);
            var marker = FeedbackTestObjects.SingleInstanceOf(markerPrefab);
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.transform.parent, Is.SameAs(screen));
        }

        [TestCase(AttackHitResult.SameTeam)]
        [TestCase(AttackHitResult.OutOfRange)]
        [TestCase(AttackHitResult.TargetCannotBeDamaged)]
        public void Shot_NotApplied_SpawnsNoDamageImpact_WithoutHitMarker(AttackHitResult result)
        {
            var impactPrefab = objects.NewPrefab("Impact");
            var damagePrefab = objects.NewPrefab("ImpactDamage");
            var noDamagePrefab = objects.NewPrefab("ImpactNoDamage");
            var markerPrefab = objects.NewPrefab("HitMarker");
            SetImpactSlots(impactPrefab, damagePrefab, noDamagePrefab, markerPrefab);

            feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, new Vector3(0f, 1.6f, 5f), null, 5f,
                result));

            Assert.That(FeedbackTestObjects.InstancesOf(noDamagePrefab), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(damagePrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(impactPrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(markerPrefab), Is.Empty);
        }

        [Test]
        public void PendingShot_ShowsMuzzleNow_AndImpactOnlyWhenResolved()
        {
            var flashPrefab = objects.NewPrefab("Flash");
            var damagePrefab = objects.NewPrefab("ImpactDamage");
            var markerPrefab = objects.NewPrefab("HitMarker");
            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", flashPrefab);
            SetImpactSlots(null, damagePrefab, null, markerPrefab);
            var pending = new PlayerShot(screen.position, Vector3.forward, new Vector3(0f, 1.6f, 5f), null, 5f, null,
                isPending: true);

            feedback.OnShot(weapon, pending);
            Assert.That(FeedbackTestObjects.InstancesOf(flashPrefab), Has.Count.EqualTo(1));
            Assert.That(feedback.InstanceCount, Is.EqualTo(1));

            feedback.OnShotResolved(weapon, pending.Resolved(null), default);
            Assert.That(feedback.InstanceCount, Is.EqualTo(1), "거절된 발은 맞은 표시가 없다");
            feedback.OnShotResolved(weapon, pending.Resolved(AttackHitResult.Applied), default);
            Assert.That(FeedbackTestObjects.InstancesOf(damagePrefab), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(markerPrefab), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(flashPrefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void Reloading_ShowsOnWeaponWhileReloading_AndClearsWhenDone()
        {
            var prefab = objects.NewPrefab("Reloading");
            FeedbackTestObjects.Set(feedback, "reloadingPrefab", prefab);
            var attack = weapon.Attack;
            attack.TryFire();
            attack.StartReload();

            feedback.UpdatePersistent();
            var reloading = feedback.ReloadingInstance;
            Assert.That(reloading, Is.Not.Null);
            Assert.That(reloading.transform.parent, Is.SameAs(weaponModel));
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1));

            attack.Tick(2f);
            feedback.UpdatePersistent();

            Assert.That(reloading == null, Is.True);
            Assert.That(feedback.ReloadingInstance, Is.Null);
        }

        [Test]
        public void AttackChanged_DestroysEverything_AndFollowsNewAttack()
        {
            var reloadingPrefab = objects.NewPrefab("Reloading");
            var flashPrefab = objects.NewPrefab("Flash");
            FeedbackTestObjects.Set(feedback, "reloadingPrefab", reloadingPrefab);
            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", flashPrefab);
            var oldAttack = weapon.Attack;
            oldAttack.TryFire();
            oldAttack.StartReload();
            feedback.UpdatePersistent();
            feedback.OnShot(weapon, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));
            Assert.That(feedback.InstanceCount, Is.EqualTo(2));

            var newAttack = new Attack(owner, rifle);
            weapon.SetAttack(newAttack);

            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(reloadingPrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(flashPrefab), Is.Empty);

            feedback.UpdatePersistent();
            Assert.That(feedback.ReloadingInstance, Is.Null, "이전 Attack의 재장전은 보이지 않는다");
            newAttack.TryFire();
            newAttack.StartReload();
            feedback.UpdatePersistent();
            Assert.That(feedback.ReloadingInstance, Is.Not.Null);
        }

        [Test]
        public void NullPrefabs_AllEvents_SpawnNothing()
        {
            Assert.DoesNotThrow(() =>
            {
                feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, null, null, 0f, null));
                feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, Vector3.forward, null, 1f,
                    AttackHitResult.Applied));
                feedback.OnShot(weapon, new PlayerShot(screen.position, Vector3.forward, Vector3.forward, null, 1f,
                    null));
                weapon.Attack.TryFire();
                weapon.Attack.StartReload();
                feedback.UpdatePersistent();
                weapon.SetAttack(new Attack(owner, rifle));
            });
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void SwapMuzzleFlashSlot_NewPrefabAppears()
        {
            var first = objects.NewPrefab("First");
            var second = objects.NewPrefab("Second");
            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", first);
            feedback.OnShot(weapon, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));

            FeedbackTestObjects.Set(feedback, "muzzleFlashPrefab", second);
            feedback.OnShot(weapon, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));

            Assert.That(FeedbackTestObjects.InstancesOf(first), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(second), Has.Count.EqualTo(1));
        }

        private void SetImpactSlots(GameObject impact, GameObject damage, GameObject noDamage, GameObject marker)
        {
            FeedbackTestObjects.Set(feedback, "impactPrefab", impact);
            FeedbackTestObjects.Set(feedback, "impactDamagePrefab", damage);
            FeedbackTestObjects.Set(feedback, "impactNoDamagePrefab", noDamage);
            FeedbackTestObjects.Set(feedback, "hitMarkerPrefab", marker);
        }

        private Unit CreateUnit(Team team)
        {
            return registry.Create(FeedbackTestObjects.UnitDefinition(), team, System.Numerics.Vector3.Zero);
        }
    }
}
