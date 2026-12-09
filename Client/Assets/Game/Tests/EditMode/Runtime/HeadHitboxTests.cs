using Game.Core;
using Game.EnemyWave.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 머리 판정(HeadHitbox, 콜라이더 없는 구)과 PlayerWeapon의 부위 판정, 탄 퍼짐 방향(#99). 실제 콜라이더에 Physics.RaycastNonAlloc을 쏴서 본다.
    /// 적은 CharacterTest 씬과 같은 모양이다: 높이 2·반경 0.4 몸 캡슐, 그 안 (0, 1.65, 0)에 반경 0.3 머리 구.
    /// 에디트 모드에서는 CharacterController가 레이캐스트에 잡히지 않아 같은 크기의 CapsuleCollider를 몸으로 쓴다.
    /// 실제 CharacterController 몸으로는 PlayMode(CharacterTest 씬)에서 확인했다.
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

        private UnitLink CreateEnemy(string name, Vector3 position, out HeadHitbox head)
        {
            var root = objects.NewGameObject(name);
            root.transform.position = position;
            var body = root.AddComponent<CapsuleCollider>();
            body.height = 2f;
            body.radius = 0.4f;
            body.center = new Vector3(0f, 1f, 0f);
            var link = root.AddComponent<UnitLink>();
            head = AddHead(root.transform);
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            link.Bind(registry.Create(definition, Team.Enemy, position.ToNumerics()));
            Physics.SyncTransforms();
            return link;
        }

        private static HeadHitbox AddHead(Transform parent)
        {
            var headObject = new GameObject("Head");
            headObject.transform.SetParent(parent, false);
            headObject.transform.localPosition = new Vector3(0f, HeadHeight, 0f);
            var head = headObject.AddComponent<HeadHitbox>();
            head.Radius = 0.3f;
            return head;
        }

        /// <summary>ray로 쏴서 가장 가까운 것의 피해 대상과 부위를 가린다(PlayerWeapon.Shoot과 같은 순서). 피해 대상이 없으면 null.</summary>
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

            zone = PlayerWeapon.ResolveZone(ray, nearestCollider, hits[nearest].distance);
            return target;
        }

        private IDamageable Shoot(Vector3 origin, out HitZone zone, out Collider nearestCollider)
        {
            return Shoot(new Ray(origin, Vector3.forward), out zone, out nearestCollider);
        }

        // ---- 구 계산 ----

        [Test]
        public void Intersects_RayVsSphere()
        {
            var head = AddHead(objects.NewGameObject("Root").transform);
            var center = head.WorldCenter;

            Assert.That(head.Intersects(new Ray(center - Vector3.forward * 5f, Vector3.forward), 10f), Is.True);
            Assert.That(head.Intersects(new Ray(center + new Vector3(0.29f, 0f, -5f), Vector3.forward), 10f), Is.True);
            Assert.That(head.Intersects(new Ray(center + new Vector3(0.31f, 0f, -5f), Vector3.forward), 10f), Is.False);
            Assert.That(head.Intersects(new Ray(center, Vector3.forward), 10f), Is.True, "원점이 구 안");
            Assert.That(head.Intersects(new Ray(center + Vector3.forward, Vector3.forward), 10f), Is.False, "구가 원점 뒤");
            Assert.That(head.Intersects(new Ray(center - Vector3.forward * 5f, Vector3.forward), 4f), Is.False, "최대 거리 너머");
        }

        [Test]
        public void WorldRadius_FollowsScale()
        {
            var root = objects.NewGameObject("Root");
            root.transform.localScale = new Vector3(2f, 1f, 1f);
            var head = AddHead(root.transform);

            Assert.That(head.WorldRadius, Is.EqualTo(0.6f).Within(1e-5f));
        }

        [Test]
        public void Head_HasNoCollider_AndBlocksNothing()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);

            Assert.That(head.GetComponent<Collider>(), Is.Null);
            var overlaps = Physics.OverlapSphere(head.WorldCenter, 0.05f);
            Assert.That(overlaps, Is.EquivalentTo(new Collider[] { link.GetComponent<CapsuleCollider>() }));
        }

        // ---- 부위 판정 ----

        [Test]
        public void RayAtHeadHeight_HitsBody_CountsAsHead()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);

            var target = Shoot(new Vector3(0f, HeadHeight, 0f), out var zone, out var nearest);

            Assert.That(target, Is.SameAs(link.Unit));
            Assert.That(nearest, Is.SameAs(link.GetComponent<CapsuleCollider>()));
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
        public void EnemyMovedThisFrame_UsesCurrentHeadPosition()
        {
            // 물리 동기화 없이 옮긴 직후에도 머리는 지금 transform으로 판정한다(예전 자리에 오판정이 나지 않는다).
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);
            var body = link.GetComponent<CapsuleCollider>();
            link.transform.position = new Vector3(0.8f, 0f, 10f);

            var oldHeadRay = new Ray(new Vector3(0f, HeadHeight, 0f), Vector3.forward);
            var newHeadRay = new Ray(new Vector3(0.8f, HeadHeight, 0f), Vector3.forward);

            Assert.That(PlayerWeapon.ResolveZone(oldHeadRay, body, 9.6f), Is.EqualTo(HitZone.Body));
            Assert.That(PlayerWeapon.ResolveZone(newHeadRay, body, 9.6f), Is.EqualTo(HitZone.Head));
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
        public void HeadUnderNestedOtherUnitLink_IsNotOwnersHead()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);
            Object.DestroyImmediate(head.gameObject);
            var rider = new GameObject("Rider");
            rider.transform.SetParent(link.transform, false);
            rider.AddComponent<UnitLink>();
            AddHead(rider.transform);

            Shoot(new Vector3(0f, HeadHeight, 0f), out var zone, out _);

            Assert.That(zone, Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void DisabledHeadHitbox_IsIgnored()
        {
            CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out var head);
            head.enabled = false;

            Shoot(new Vector3(0f, HeadHeight, 0f), out var zone, out _);

            Assert.That(zone, Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void NonUnitCollider_IsBody()
        {
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();

            Assert.That(PlayerWeapon.ResolveZone(new Ray(Vector3.zero, Vector3.forward), wall, 1f),
                Is.EqualTo(HitZone.Body));
            Assert.That(PlayerWeapon.ResolveZone(new Ray(Vector3.zero, Vector3.forward), null, 1f),
                Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void WallInFrontOfHead_NoTarget()
        {
            CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);
            var wall = objects.NewGameObject("Wall");
            wall.AddComponent<BoxCollider>().size = new Vector3(4f, 4f, 0.2f);
            wall.transform.position = new Vector3(0f, 1f, 5f);
            Physics.SyncTransforms();

            var target = Shoot(new Vector3(0f, HeadHeight, 0f), out _, out var nearest);

            Assert.That(target, Is.Null);
            Assert.That(nearest, Is.SameAs(wall.GetComponent<BoxCollider>()));
        }

        [Test]
        public void DownedEnemy_BodyOff_ShotPassesThrough()
        {
            var link = CreateEnemy("Enemy", new Vector3(0f, 0f, 10f), out _);
            link.Unit.TakeDamage(new DamageInfo(link.Unit.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();

            Assert.That(link.Unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(Shoot(new Vector3(0f, HeadHeight, 0f), out _, out var nearest), Is.Null);
            Assert.That(nearest, Is.Null);
        }

        // ---- 빌더가 만드는 적(배불뚝이, 키다리)의 머리(#144) ----

        [TestCase(EnemyWaveSceneBuilder.PotbellyRadius, EnemyWaveSceneBuilder.PotbellyHeight)]
        [TestCase(EnemyWaveSceneBuilder.LankyRadius, EnemyWaveSceneBuilder.LankyHeight)]
        public void BuiltEnemyHead_InsideBody_AndInsideSkinHitSurface(float radius, float height)
        {
            var skin = DefaultSkinWidth();
            EnemyWaveSceneBuilder.HeadSphere(radius, height, skin, out var centerHeight, out var headRadius);

            Assert.That(headRadius, Is.GreaterThan(0.1f), "맞힐 만한 크기");
            Assert.That(SphereInsideCapsule(centerHeight, headRadius, radius, 0f, height), Is.True,
                "보이는 몸 캡슐 안");
            // 실제 맞는 면은 반지름과 위아래가 skin만큼 안쪽이다. 머리 구가 통째로 그 안이면 겹치는 영역은 머리 전체다.
            Assert.That(SphereInsideCapsule(centerHeight, headRadius, radius - skin, skin, height - skin), Is.True,
                "skin을 뺀 실제 맞는 면 안");
            Assert.That(centerHeight - headRadius, Is.GreaterThan(height * 0.5f), "몸 가운데(가슴)보다 위");
        }

        [TestCase(EnemyWaveSceneBuilder.PotbellyRadius, EnemyWaveSceneBuilder.PotbellyHeight)]
        [TestCase(EnemyWaveSceneBuilder.LankyRadius, EnemyWaveSceneBuilder.LankyHeight)]
        public void BuiltEnemy_RayAtHeadHeightIsHead_AtChestHeightIsBody(float radius, float height)
        {
            var skin = DefaultSkinWidth();
            EnemyWaveSceneBuilder.HeadSphere(radius, height, skin, out var centerHeight, out var headRadius);
            var position = new Vector3(0f, 0f, 10f);
            var root = objects.NewGameObject("Enemy");
            root.transform.position = position;
            // 에디트 모드에서는 CharacterController가 레이에 잡히지 않으므로, 실제 맞는 면(skin만큼 안쪽) 크기의 캡슐을 몸으로 쓴다.
            var body = root.AddComponent<CapsuleCollider>();
            body.radius = radius - skin;
            body.height = height - 2f * skin;
            body.center = new Vector3(0f, height * 0.5f, 0f);
            var link = root.AddComponent<UnitLink>();
            var headObject = new GameObject("Head");
            headObject.transform.SetParent(root.transform, false);
            headObject.transform.localPosition = new Vector3(0f, centerHeight, 0f);
            headObject.AddComponent<HeadHitbox>().Radius = headRadius;
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            link.Bind(registry.Create(definition, Team.Enemy, position.ToNumerics()));
            Physics.SyncTransforms();

            Assert.That(Shoot(new Vector3(0f, centerHeight, 0f), out var headZone, out _), Is.SameAs(link.Unit));
            Assert.That(headZone, Is.EqualTo(HitZone.Head));
            Assert.That(Shoot(new Vector3(0f, centerHeight + headRadius * 0.8f, 0f), out var crownZone, out _),
                Is.SameAs(link.Unit), "머리 윗부분도 몸에 맞는다");
            Assert.That(crownZone, Is.EqualTo(HitZone.Head));
            Assert.That(Shoot(new Vector3(0f, height * 0.5f, 0f), out var chestZone, out _), Is.SameAs(link.Unit));
            Assert.That(chestZone, Is.EqualTo(HitZone.Body));
        }

        /// <summary>빌더가 바꾸지 않는 CharacterController의 기본 skinWidth.</summary>
        private static float DefaultSkinWidth()
        {
            // 레이 판정에 끼지 않게 값만 읽고 바로 지운다.
            var probe = new GameObject("SkinProbe");
            try
            {
                return probe.AddComponent<CharacterController>().skinWidth;
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }
        }

        /// <summary>축(발 쪽 bottom ~ 머리 쪽 top, 세로) 위에 중심이 있는 구가 캡슐 안에 통째로 드는지.</summary>
        private static bool SphereInsideCapsule(float sphereHeight, float sphereRadius, float capsuleRadius, float bottom,
            float top)
        {
            // 구 중심에서 캡슐 축 선분까지의 거리에 구 반경을 더해 캡슐 반지름을 넘지 않으면 안이다.
            var axisDistance = Mathf.Max(0f, sphereHeight - (top - capsuleRadius), bottom + capsuleRadius - sphereHeight);
            return axisDistance + sphereRadius <= capsuleRadius + 1e-5f;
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
