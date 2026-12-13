using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake가 불리지 않는다. Initialize를 직접 부른다.
    public class GateFeedbackTests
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
            link.transform.position = new Vector3(0f, 2f, -20f);
            link.transform.localScale = new Vector3(8f, 4f, 1f);
            var prefab = objects.NewPrefab("GateDamaged");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", prefab);
            FeedbackTestObjects.Set(feedback, "offset", new Vector3(0f, 0f, 1f));
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);

            gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.SameAs(link.transform));
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(0f, 2f, -19f)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(instance.transform.lossyScale, Vector3.one), Is.LessThan(1e-4f));
        }

        [Test]
        public void Destroyed_ShowsPersistent_UntilRebind()
        {
            var feedback = CreateFeedback(out var link);
            var damagedPrefab = objects.NewPrefab("GateDamaged");
            var destroyedPrefab = objects.NewPrefab("GateDestroyed");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", damagedPrefab);
            FeedbackTestObjects.Set(feedback, "destroyedPrefab", destroyedPrefab);
            var oldGate = new Gate(Team.Player, 100);
            link.Bind(oldGate);

            oldGate.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            var destroyed = feedback.DestroyedInstance;
            Assert.That(destroyed, Is.Not.Null);
            Assert.That(feedback.InstanceCount, Is.EqualTo(2));

            link.Bind(new Gate(Team.Player, 100));

            Assert.That(destroyed == null, Is.True);
            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(damagedPrefab), Is.Empty);
        }

        [Test]
        public void Unbind_DestroysEverything_AndStopsListening()
        {
            var feedback = CreateFeedback(out var link);
            var damagedPrefab = objects.NewPrefab("GateDamaged");
            var destroyedPrefab = objects.NewPrefab("GateDestroyed");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", damagedPrefab);
            FeedbackTestObjects.Set(feedback, "destroyedPrefab", destroyedPrefab);
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);
            gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            link.Unbind();
            Assert.That(feedback.InstanceCount, Is.Zero);

            gate.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void Initialize_AlreadyBoundDestroyedGate_ShowsDestroyed()
        {
            var gameObject = objects.NewGameObject("Base");
            var link = gameObject.AddComponent<GateLink>();
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);
            gate.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            var feedback = gameObject.AddComponent<GateFeedback>();
            FeedbackTestObjects.Set(feedback, "destroyedPrefab", objects.NewPrefab("GateDestroyed"));

            feedback.Initialize();

            Assert.That(feedback.DestroyedInstance, Is.Not.Null);
        }

        [Test]
        public void NullPrefabs_AllEvents_SpawnNothing()
        {
            var feedback = CreateFeedback(out var link);
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);

            Assert.DoesNotThrow(() =>
            {
                gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
                gate.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
                link.Bind(new Gate(Team.Player, 100));
                link.Unbind();
            });
            Assert.That(feedback.InstanceCount, Is.Zero);
        }

        [Test]
        public void SwapDamagedSlot_NewPrefabAppears()
        {
            var feedback = CreateFeedback(out var link);
            var first = objects.NewPrefab("First");
            var second = objects.NewPrefab("Second");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", first);
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);
            gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            FeedbackTestObjects.Set(feedback, "damagedPrefab", second);
            gate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.That(FeedbackTestObjects.InstancesOf(first), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(second), Has.Count.EqualTo(1));
        }

        private GateFeedback CreateFeedback(out GateLink link)
        {
            var gameObject = objects.NewGameObject("Base");
            var feedback = gameObject.AddComponent<GateFeedback>();
            link = gameObject.GetComponent<GateLink>();
            feedback.Initialize();
            return feedback;
        }
    }
}
