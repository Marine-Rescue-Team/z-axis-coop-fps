using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 Awake·LateUpdate가 불리지 않는다. Initialize와 UpdatePersistent를 직접 부른다.
    public class UnitFeedbackTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Damaged_SpawnsDamagedPrefab_AttachedToAnchorAtOffset()
        {
            var feedback = CreateFeedback(out var link);
            var anchor = objects.NewGameObject("Anchor").transform;
            anchor.position = new Vector3(1f, 2f, 3f);
            var prefab = objects.NewPrefab("Damaged");
            FeedbackTestObjects.Set(feedback, "anchor", anchor);
            FeedbackTestObjects.Set(feedback, "offset", new Vector3(0f, 1f, 0f));
            FeedbackTestObjects.Set(feedback, "damagedPrefab", prefab);
            var unit = CreateUnit();
            link.Bind(unit);

            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.transform.parent, Is.SameAs(anchor));
            Assert.That(Vector3.Distance(instance.transform.position, new Vector3(1f, 3f, 3f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void Damaged_AnchorWithStretchedScale_KeepsPrefabWorldScale()
        {
            var feedback = CreateFeedback(out var link);
            link.transform.localScale = new Vector3(1f, 2f, 1f);
            var prefab = objects.NewPrefab("Damaged");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", prefab);
            var unit = CreateUnit();
            link.Bind(unit);

            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            var instance = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(instance.transform.parent, Is.SameAs(link.transform));
            Assert.That(Vector3.Distance(instance.transform.lossyScale, Vector3.one), Is.LessThan(1e-4f));
        }

        [Test]
        public void Downed_ShowsPersistent_UntilRevived_ThenSpawnsRevived()
        {
            var feedback = CreateFeedback(out var link);
            var downedPrefab = objects.NewPrefab("Downed");
            var revivedPrefab = objects.NewPrefab("Revived");
            FeedbackTestObjects.Set(feedback, "downedPrefab", downedPrefab);
            FeedbackTestObjects.Set(feedback, "revivedPrefab", revivedPrefab);
            var unit = CreateUnit();
            link.Bind(unit);

            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            var downed = feedback.DownedInstance;
            Assert.That(downed, Is.Not.Null);
            feedback.UpdatePersistent();
            Assert.That(FeedbackTestObjects.InstancesOf(downedPrefab), Has.Count.EqualTo(1), "프레임마다 다시 띄우지 않는다");

            unit.Revive(System.Numerics.Vector3.Zero, 100);

            Assert.That(downed == null, Is.True, "부활하면 쓰러짐 표시를 지운다");
            Assert.That(feedback.DownedInstance, Is.Null);
            Assert.That(FeedbackTestObjects.InstancesOf(revivedPrefab), Has.Count.EqualTo(1));
        }

        [Test]
        public void Invincible_ShowsWhileInvincible_AndClearsWhenItEnds()
        {
            var feedback = CreateFeedback(out var link);
            var prefab = objects.NewPrefab("Invincible");
            FeedbackTestObjects.Set(feedback, "invinciblePrefab", prefab);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(reviveInvincibleDuration: 3f), Team.Enemy,
                System.Numerics.Vector3.Zero);
            link.Bind(unit);
            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            unit.Revive(System.Numerics.Vector3.Zero, 100);

            feedback.UpdatePersistent();
            var invincible = feedback.InvincibleInstance;
            Assert.That(invincible, Is.Not.Null);
            Assert.That(invincible.transform.parent, Is.SameAs(link.transform));

            registry.Tick(3f);
            feedback.UpdatePersistent();

            Assert.That(invincible == null, Is.True);
            Assert.That(feedback.InvincibleInstance, Is.Null);
        }

        [Test]
        public void Rebind_DestroysPersistentAndOneShots_AndStopsListeningToOldUnit()
        {
            var feedback = CreateFeedback(out var link);
            var damagedPrefab = objects.NewPrefab("Damaged");
            var downedPrefab = objects.NewPrefab("Downed");
            FeedbackTestObjects.Set(feedback, "damagedPrefab", damagedPrefab);
            FeedbackTestObjects.Set(feedback, "downedPrefab", downedPrefab);
            var oldUnit = CreateUnit();
            link.Bind(oldUnit);
            oldUnit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.EqualTo(2));

            link.Bind(CreateUnit());

            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(damagedPrefab), Is.Empty);
            Assert.That(FeedbackTestObjects.InstancesOf(downedPrefab), Is.Empty);

            oldUnit.Revive(System.Numerics.Vector3.Zero, 100);
            oldUnit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
            Assert.That(feedback.InstanceCount, Is.Zero, "이전 판 유닛의 사건은 보이지 않는다");
        }

        [Test]
        public void Unbind_OrRemoved_DestroysEverything()
        {
            var feedback = CreateFeedback(out var link);
            var downedPrefab = objects.NewPrefab("Downed");
            FeedbackTestObjects.Set(feedback, "downedPrefab", downedPrefab);
            var unit = CreateUnit();
            link.Bind(unit);
            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            Assert.That(feedback.DownedInstance, Is.Not.Null);

            unit.Remove();

            Assert.That(feedback.InstanceCount, Is.Zero);
            Assert.That(FeedbackTestObjects.InstancesOf(downedPrefab), Is.Empty);
        }

        [Test]
        public void Initialize_AlreadyBoundDownedUnit_ShowsDowned()
        {
            var gameObject = objects.NewGameObject("Enemy");
            var link = gameObject.AddComponent<UnitLink>();
            var unit = CreateUnit();
            link.Bind(unit);
            unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            var feedback = gameObject.AddComponent<UnitFeedback>();
            var prefab = objects.NewPrefab("Downed");
            FeedbackTestObjects.Set(feedback, "downedPrefab", prefab);

            feedback.Initialize();

            Assert.That(feedback.DownedInstance, Is.Not.Null);
        }

        [Test]
        public void NullPrefabs_AllEvents_SpawnNothing()
        {
            var feedback = CreateFeedback(out var link);
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(reviveInvincibleDuration: 3f), Team.Enemy,
                System.Numerics.Vector3.Zero);
            link.Bind(unit);

            Assert.DoesNotThrow(() =>
            {
                unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
                feedback.UpdatePersistent();
                unit.Revive(System.Numerics.Vector3.Zero, 100);
                feedback.UpdatePersistent();
                link.Bind(CreateUnit());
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
            var unit = CreateUnit();
            link.Bind(unit);
            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            FeedbackTestObjects.Set(feedback, "damagedPrefab", second);
            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.That(FeedbackTestObjects.InstancesOf(first), Has.Count.EqualTo(1));
            Assert.That(FeedbackTestObjects.InstancesOf(second), Has.Count.EqualTo(1));
        }

        private UnitFeedback CreateFeedback(out UnitLink link)
        {
            var gameObject = objects.NewGameObject("Enemy");
            var feedback = gameObject.AddComponent<UnitFeedback>();
            link = gameObject.GetComponent<UnitLink>();
            feedback.Initialize();
            return feedback;
        }

        private Unit CreateUnit()
        {
            return registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy, System.Numerics.Vector3.Zero);
        }
    }
}
