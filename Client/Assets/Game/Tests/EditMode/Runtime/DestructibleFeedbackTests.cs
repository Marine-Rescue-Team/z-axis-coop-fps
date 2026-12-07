using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake가 불리지 않는다. Initialize를 직접 부른다.
    public class DestructibleFeedbackTests
    {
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
        }

        [Test]
        public void Damaged_SpawnsDamagedPrefab_AttachedAtOffset()
        {
            var feedback = CreateFeedback(out var link);
            link.transform.position = new Vector3(3f, 0.5f, 2f);
            var prefab = objects.NewPrefab("CrateDamaged");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", prefab);
            FeedbackTestObjects.Set(feedback, "offset", new Vector3(0f, 0.5f, 0f));
            var crate = new Destructible(50);
            link.Bind(crate);

            crate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.SameAs(link.transform));
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(3f, 1f, 2f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void Broken_ByDamageOrCharge_SpawnsBrokenPrefab_NotAttached()
        {
            var feedback = CreateFeedback(out var link);
            link.transform.position = new Vector3(-8f, 0.5f, 1f);
            var prefab = objects.NewPrefab("CrateBroken");
            FeedbackTestObjects.Set(feedback, "brokenPrefab", prefab);
            var shot = new Destructible(50);
            link.Bind(shot);

            shot.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.Null);
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(-8f, 0.5f, 1f)), Is.LessThan(1e-4f));

            var charged = new Destructible(50);
            link.Bind(charged);
            new ChargeBreaker(() => true, _ => { }).TryBreak(charged, 0f);

            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Has.Count.EqualTo(1));
            Assert.That(instance == null, Is.True);
        }

        [Test]
        public void Rebind_ClearsEverything()
        {
            var feedback = CreateFeedback(out var link);
            var damagedPrefab = objects.NewPrefab("CrateDamaged");
            var brokenPrefab = objects.NewPrefab("CrateBroken");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", damagedPrefab);
            FeedbackTestObjects.Set(feedback, "brokenPrefab", brokenPrefab);
            var crate = new Destructible(50);
            link.Bind(crate);
            crate.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.EqualTo(2));

            link.ResetNew();

            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(damagedPrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(brokenPrefab), Is.Empty);
        }

        [Test]
        public void Unbind_ClearsEverything_AndStopsListening()
        {
            var feedback = CreateFeedback(out var link);
            FeedbackTestObjects.Set(feedback, "damagedPrefab", objects.NewPrefab("CrateDamaged"));
            FeedbackTestObjects.Set(feedback, "brokenPrefab", objects.NewPrefab("CrateBroken"));
            var crate = new Destructible(50);
            link.Bind(crate);
            crate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            link.Unbind();
            Assert.That(feedback.InstanceCount, Is.Zero);

            crate.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void Respawn_ClearsAndListensToTheNewDestructible()
        {
            var feedback = CreateFeedback(out var link);
            var damagedPrefab = objects.NewPrefab("CrateDamaged");
            var brokenPrefab = objects.NewPrefab("CrateBroken");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", damagedPrefab);
            FeedbackTestObjects.Set(feedback, "brokenPrefab", brokenPrefab);
            link.ResetNew();
            link.Destructible.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.EqualTo(2));

            link.Tick(DestructibleLink.DefaultRespawnDelay);

            Assert.That(link.Destructible.IsBroken, Is.False);
            Assert.That(feedback.InstanceCount, Is.Zero);

            link.Destructible.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
            Assert.That(FeedbackTestObjects.InstancesOf(damagedPrefab), Has.Count.EqualTo(1));
            link.Destructible.Break();
            Assert.That(FeedbackTestObjects.InstancesOf(brokenPrefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void Initialize_AlreadyBound_Listens()
        {
            var gameObject = objects.NewGameObject("Crate");
            var link = gameObject.AddComponent<DestructibleLink>();
            var crate = new Destructible(50);
            link.Bind(crate);
            var feedback = gameObject.AddComponent<DestructibleFeedback>();
            FeedbackTestObjects.Set(feedback, "brokenPrefab", objects.NewPrefab("CrateBroken"));

            feedback.Initialize();
            crate.Break();

            Assert.That(feedback.InstanceCount, Is.EqualTo(1));
        }

        [Test]
        public void NullPrefabs_AllEvents_SpawnNothing()
        {
            var feedback = CreateFeedback(out var link);
            var crate = new Destructible(50);
            link.Bind(crate);

            Assert.DoesNotThrow(() =>
            {
                crate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
                crate.Break();
                link.ResetNew();
                link.Unbind();
            });
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        private DestructibleFeedback CreateFeedback(out DestructibleLink link)
        {
            var gameObject = objects.NewGameObject("Crate");
            var feedback = gameObject.AddComponent<DestructibleFeedback>();
            link = gameObject.GetComponent<DestructibleLink>();
            feedback.Initialize();
            return feedback;
        }
    }
}
