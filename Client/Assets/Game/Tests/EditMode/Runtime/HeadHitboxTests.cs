using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 머리 판정(HeadHitbox)과 PlayerWeapon의 부위 판정, 탄 퍼짐 방향(#99). 실제 콜라이더에 Physics.RaycastNonAlloc을 쏴서 본다.
    /// 적은 EmberMatch 씬과 같은 모양이다: 높이 2·반경 0.4 몸 캡슐, 그 안 (0, 1.65, 0)에 반경 0.3 머리 구.
    /// 에디트 모드에서는 CharacterController가 레이캐스트에 잡히지 않아, 레이를 쏘는 시험은 같은 크기의 CapsuleCollider를 몸으로 쓴다.
    /// 실제 CharacterController 몸으로는 PlayMode(EmberMatch 씬)에서 확인했다.
    /// </summary>
    public class HeadHitboxTests
    {
        private const float HeadHeight = 1.65f;
        private const float ChestHeight = 1.0f;

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private Transform shooter;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();
            shooter = objects.NewGameObject("Shooter").transform;
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        private UnitLink CreateEnemy(string name, Vector3 position, out SphereCollider head,
            bool controllerBody = false)
        {
            var root = objects.NewGameObject(name);
            root.transform.position = position;
            if (controllerBody)
            {
                var controller = root.AddComponent<CharacterController>();
                controller.height = 2f;
                controller.radius = 0.4f;
                controller.center = new Vector3(0f, 1f, 0f);
            }
            else
            {
                var body = root.AddComponent<CapsuleCollider>();
                body.height = 2f;
                body.radius = 0.4f;
                body.center = new Vector3(0f, 1f, 0f);
            }

            var link = root.AddComponent<UnitLink>();
            var headObject = new GameObject("Head");
            headObject.transform.SetParent(root.transform, false);
            headObject.transform.localPosition = new Vector3(0f, HeadHeight, 0f);
            head = headObject.AddComponent<SphereCollider>();
            head.radius = 0.3f;
            headObject.AddComponent<HeadHitbox>();
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            link.Bind(registry.Create(definition, Team.Enemy, position.ToNumerics()));
            Physics.SyncTransforms();
            return link;
        }

        /// <summary>origin에서 +z로 쏴서 가장 가까운 것의 피해 대상과 부위를 가린다. 피해 대상이 없으면 null.</summary>
        private IDamageable Shoot(Vector3 origin, out HitZone zone, out Collider nearestCollider)
        {
            return Shoot(new Ray(origin, Vector3.forward), out zone, out nearestCollider);
        }

        private IDamageable Shoot(Ray ray, out HitZone zone, out Collider nearestCollider)
        {
            zone = HitZone.Body;
            nearestCollider = null;
            var count = Physics.RaycastNonAlloc(ray, hits, 200f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            var nearest = PlayerWeapon.FindNearest(hits, count, shooter);
            if (nearest < 0)
            {
                return null;
            }

            nearestCollider = hits[nearest].collider;
            if (!UnitLink.TryGetDamageable(nearestCollider, out var target))
            {
                return null;
            }

            zone = PlayerWeapon.ResolveZone(hits, count, nearest, target);
            return target;
        }

        [Test]
        public void ZoneOf_MarkedColliderIsHead_OthersAndNullAreBody()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);

            Assert.That(HeadHitbox.ZoneOf(head), Is.EqualTo(HitZone.Head));
            Assert.That(HeadHitbox.ZoneOf(link.GetComponent<CapsuleCollider>()), Is.EqualTo(HitZone.Body));
            Assert.That(HeadHitbox.ZoneOf(null), Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void HeadCollider_IsNotTrigger_AndFindsUnitThroughParent()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);

            Assert.That(head.isTrigger, Is.False);
            Assert.That(UnitLink.TryGetDamageable(head, out var target), Is.True);
            Assert.That(target, Is.SameAs(link.Unit));
        }

        [Test]
        public void RayAtHeadHeight_HitsBodyFirst_ButCountsAsHead()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);

            var target = Shoot(new Vector3(0f, HeadHeight, 0f), out var zone, out var nearest);

            Assert.That(target, Is.SameAs(link.Unit));
            Assert.That(nearest, Is.SameAs(link.GetComponent<CapsuleCollider>()), "머리는 몸 안이라 몸이 먼저 맞는다");
            Assert.That(zone, Is.EqualTo(HitZone.Head));
        }

        [Test]
        public void RayAtChestHeight_IsBody()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);

            var target = Shoot(new Vector3(0f, ChestHeight, 0f), out var zone, out _);

            Assert.That(target, Is.SameAs(link.Unit));
            Assert.That(zone, Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void RayThroughBodyOfOneEnemy_AndHeadOfAnotherBehind_IsBody()
        {
            var front = CreateEnemy("Front", new Vector3(0f, 0f, 10f), out _);
            // 뒤 적의 머리가 앞 적의 가슴 높이에 오게 낮춘다.
            CreateEnemy("Behind", new Vector3(0f, ChestHeight - HeadHeight, 15f), out _);

            var target = Shoot(new Vector3(0f, ChestHeight, 0f), out var zone, out _);

            Assert.That(target, Is.SameAs(front.Unit));
            Assert.That(zone, Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void WallInFrontOfHead_NoTarget()
        {
            CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);
            var wall = objects.NewGameObject("Wall");
            wall.AddComponent<BoxCollider>().size = new Vector3(4f, 4f, 0.2f);
            wall.transform.position = new Vector3(0f, 1f, 5f);
            Physics.SyncTransforms();

            var target = Shoot(new Vector3(0f, HeadHeight, 0f), out var zone, out var nearest);

            Assert.That(target, Is.Null);
            Assert.That(nearest, Is.SameAs(wall.GetComponent<BoxCollider>()));
            Assert.That(zone, Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void DownedEnemy_HeadAndBodyOff_ShotPassesThrough()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);
            link.Unit.TakeDamage(new DamageInfo(link.Unit.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();

            Assert.That(link.Unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(head.enabled, Is.False);
            Assert.That(Shoot(new Vector3(0f, HeadHeight, 0f), out _, out var nearest), Is.Null);
            Assert.That(nearest, Is.Null);
        }

        [Test]
        public void IgnoreOwnController_ControllerDoesNotCollideWithOwnHead_EvenAfterToggle()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head, controllerBody: true);
            var controller = link.GetComponent<CharacterController>();

            // 에디트 모드에서는 Awake가 불리지 않으므로 직접 부른다.
            head.GetComponent<HeadHitbox>().IgnoreOwnController();

            Assert.That(Physics.GetIgnoreCollision(controller, head), Is.True);
            head.enabled = false;
            head.enabled = true;
            Assert.That(Physics.GetIgnoreCollision(controller, head), Is.True);
        }

        // ---- 탄 퍼짐 방향 ----

        [Test]
        public void SpreadDirection_ZeroSpread_IsExactlyForward()
        {
            var forward = new Vector3(0.3f, 0.1f, 0.9f).normalized;

            Assert.That(PlayerWeapon.SpreadDirection(forward, Vector3.up, 0f, 0.7f, 0.2f), Is.EqualTo(forward));
        }

        [Test]
        public void SpreadDirection_StaysWithinSpread_AndReachesEdgeAtUOne()
        {
            var forward = new Vector3(0.3f, 0.1f, 0.9f).normalized;
            var random = new System.Random(99);
            var maxAngle = 0f;
            for (var i = 0; i < 2000; i++)
            {
                var direction = PlayerWeapon.SpreadDirection(forward, Vector3.up, 1.5f, (float)random.NextDouble(),
                    (float)random.NextDouble());
                Assert.That(direction.magnitude, Is.EqualTo(1f).Within(1e-5f));
                maxAngle = Mathf.Max(maxAngle, Vector3.Angle(forward, direction));
            }

            Assert.That(maxAngle, Is.LessThanOrEqualTo(1.5f + 0.01f));
            Assert.That(maxAngle, Is.GreaterThan(1.4f), "고르게 흩어지면 2000발 가운데 가장자리 근처도 나온다");

            for (var v = 0f; v < 1f; v += 0.125f)
            {
                var edge = PlayerWeapon.SpreadDirection(forward, Vector3.up, 1.5f, 1f, v);
                Assert.That(Vector3.Angle(forward, edge), Is.EqualTo(1.5f).Within(0.01f));
            }
        }

        [Test]
        public void SpreadDirection_ForwardParallelToUp_StillWorks()
        {
            var edge = PlayerWeapon.SpreadDirection(Vector3.up, Vector3.up, 1f, 1f, 0.3f);

            Assert.That(Vector3.Angle(Vector3.up, edge), Is.EqualTo(1f).Within(0.01f));
        }
    }
}
