using Game.Core;
using Game.EnemyWave.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 머리 판정(HeadHitbox, 콜라이더 없는 구)과 PlayerWeapon의 부위 판정, 탄 퍼짐 방향(#99). 실제 콜라이더에 Physics.RaycastNonAlloc을 쏴서 본다.
    /// 적은 CharacterTest 씬과 같은 모양이다: 높이 2·반경 0.4 몸 캡슐, 그 안 (0, 1.65, 0)에 반경 0.3 머리 구.
    /// 여기 몸은 물리 모양 그대로 맞는 CapsuleCollider다. CharacterController 몸(선언된 캡슐로 맞는다, #237)은 BodyHitShapeTests와
    /// 아래 빌더 적 테스트에서 본다.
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
            if (!PlayerWeapon.FindHit(ray, 200f, Physics.DefaultRaycastLayers, shooter, hits, out nearestCollider,
                    out _, out var distance))
            {
                return null;
            }

            if (!UnitLink.TryGetDamageable(nearestCollider, out var target))
            {
                return null;
            }

            zone = PlayerWeapon.ResolveZone(ray, nearestCollider, distance);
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

        // ---- 빌더가 만드는 적(배불뚝이, 키다리, 보스 3종)의 머리(#144, #237) ----
        // 사격의 몸 판정은 CharacterController에 선언된 캡슐이다(#237). 머리 구는 빌더 공식(HeadSphere)대로 보이는 머리(몸 꼭대기 바로 아래)에 두고,
        // 보이는 몸(Visual, 늘린 캡슐 메시)과 선언된 캡슐 안에 통째로 든다.

        [TestCase("Assets/Game/Prefabs/Enemies/Potbelly.prefab")]
        [TestCase("Assets/Game/Prefabs/Enemies/Lanky.prefab")]
        [TestCase("Assets/Game/Prefabs/Enemies/ToySoldier.prefab")]
        [TestCase("Assets/Game/Prefabs/Enemies/FakeSanta.prefab")]
        [TestCase("Assets/Game/Prefabs/Enemies/TreeMan.prefab")]
        public void EnemyPrefab_HasOneHead_AtBuilderValue_InsideVisualAndDeclaredBody(string path)
        {
            // 빌더 공식(HeadSphere)을 바꾸고 프리팹을 맞추지 않았으면 여기서 실패한다.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            var root = prefab.transform;

            Transform headTransform = null;
            var headCount = 0;
            foreach (Transform child in root)
            {
                if (child.name == "Head")
                {
                    headTransform = child;
                    headCount++;
                }
            }

            Assert.That(headCount, Is.EqualTo(1), "맨 위 오브젝트 바로 아래 Head는 하나");
            Assert.That(prefab.GetComponentsInChildren<HeadHitbox>(true).Length, Is.EqualTo(1));
            Assert.That(headTransform.gameObject.activeSelf, Is.True);
            Assert.That(headTransform.GetComponent<Collider>(), Is.Null);
            Assert.That(headTransform.localScale, Is.EqualTo(Vector3.one));
            var hitbox = headTransform.GetComponent<HeadHitbox>();
            Assert.That(hitbox, Is.Not.Null);
            Assert.That(hitbox.enabled, Is.True);

            var controller = prefab.GetComponent<CharacterController>();
            Assert.That(controller, Is.Not.Null);
            var bodyCenter = controller.center;
            var halfHeight = controller.height * 0.5f;
            var headCenter = root.InverseTransformPoint(hitbox.WorldCenter);
            var headRadius = hitbox.WorldRadius;

            Assert.That(SphereInsideCapsule(headCenter - bodyCenter, headRadius, controller.radius, halfHeight), Is.True,
                $"머리 구(중심 {headCenter.y:F3}, 반경 {headRadius:F3})가 선언된 몸 캡슐" +
                $"(꼭대기 {bodyCenter.y + halfHeight:F3}, 반지름 {controller.radius:F3}) 안");
            Assert.That(headCenter.y - headRadius, Is.GreaterThan(bodyCenter.y), "머리 아랫면이 몸 중심보다 위");

            EnemyWaveSceneBuilder.HeadSphere(controller.radius, controller.height, out var expectedHeight,
                out var expectedRadius);
            Assert.That(headCenter.x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(headCenter.z, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(headCenter.y, Is.EqualTo(expectedHeight).Within(1e-4f), "머리 구 높이가 빌더 공식 값");
            Assert.That(headRadius, Is.EqualTo(expectedRadius).Within(1e-4f), "머리 구 반경이 빌더 공식 값");

            var visual = root.Find("Visual");
            Assert.That(visual, Is.Not.Null);
            if (path.EndsWith("/Lanky.prefab") || path.EndsWith("/ToySoldier.prefab"))
            {
                // 키다리(#272)와 장난감 병정(#313)은 늘린 캡슐이 아니라 모델이다. 보이는 머리와의 관계는 LankyPrefabTests와 ToySoldierPrefabTests가 본다.
                return;
            }

            Assert.That(SphereInsideStretchedCapsuleMesh(headCenter, headRadius, visual), Is.True,
                $"머리 구(중심 {headCenter.y:F3}, 반경 {headRadius:F3})가 보이는 몸 안");
        }

        /// <summary>
        /// 축 위의 구(중심 center, 반경 radius, 맨 위 오브젝트 기준)가 visual(기본 캡슐 메시: 반지름 0.5, 높이 2를 축마다 늘린 것) 안에 드는지.
        /// 구 겉면의 점들을 메시 기준으로 옮겨 기본 캡슐 안인지 본다.
        /// </summary>
        private static bool SphereInsideStretchedCapsuleMesh(Vector3 center, float radius, Transform visual)
        {
            var scale = visual.localScale;
            for (var i = 0; i <= 180; i++)
            {
                var angle = i * Mathf.PI / 180f;
                foreach (var side in new[] { Vector3.right, Vector3.forward })
                {
                    var point = center + side * (Mathf.Sin(angle) * radius) + Vector3.up * (Mathf.Cos(angle) * radius);
                    var local = point - visual.localPosition;
                    local = new Vector3(local.x / scale.x, local.y / scale.y, local.z / scale.z);
                    var axis = new Vector3(0f, Mathf.Clamp(local.y, -0.5f, 0.5f), 0f);
                    if ((local - axis).magnitude > 0.5f + 1e-4f)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        [TestCase(EnemyWaveSceneBuilder.PotbellyRadius, EnemyWaveSceneBuilder.PotbellyHeight)]
        [TestCase(EnemyWaveSceneBuilder.LankyRadius, EnemyWaveSceneBuilder.LankyHeight)]
        [TestCase(BossAssetBuilder.BossRadius, BossAssetBuilder.ToySoldierHeight)]
        [TestCase(BossAssetBuilder.BossRadius, BossAssetBuilder.FakeSantaHeight)]
        [TestCase(BossAssetBuilder.BossRadius, BossAssetBuilder.TreeManHeight)]
        public void BuiltEnemy_HeadUpToTopIsHead_ChestIsBody_AboveTopMisses(float radius, float height)
        {
            EnemyWaveSceneBuilder.HeadSphere(radius, height, out var centerHeight, out var headRadius);
            Assert.That(centerHeight + headRadius, Is.EqualTo(height - 0.02f).Within(1e-4f), "머리 꼭대기는 몸 꼭대기 2cm 아래");
            var position = new Vector3(0f, 0f, 10f);
            var root = objects.NewGameObject("Enemy");
            root.transform.position = position;
            // 빌더와 같은 CharacterController 몸. 에디트 모드에서는 물리에 잡히지 않아 선언된 캡슐 계산만으로 맞는다.
            var body = root.AddComponent<CharacterController>();
            body.radius = radius;
            body.height = height;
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
            Assert.That(Shoot(new Vector3(0f, centerHeight + headRadius * 0.9f, 0f), out var crownZone, out _),
                Is.SameAs(link.Unit), "머리 꼭대기도 몸에 맞는다");
            Assert.That(crownZone, Is.EqualTo(HitZone.Head));
            Assert.That(Shoot(new Vector3(0f, height * 0.5f, 0f), out var chestZone, out _), Is.SameAs(link.Unit));
            Assert.That(chestZone, Is.EqualTo(HitZone.Body));
            Assert.That(Shoot(new Vector3(radius - 0.02f, height * 0.5f, 0f), out var edgeZone, out _),
                Is.SameAs(link.Unit), "보이는 몸의 옆 가장자리");
            Assert.That(edgeZone, Is.EqualTo(HitZone.Body));
            // 보이는 몸의 꼭대기 바로 위와 옆 바깥은 맞지 않는다.
            Assert.That(Shoot(new Vector3(0f, height + 0.02f, 0f), out _, out var aboveTop), Is.Null);
            Assert.That(aboveTop, Is.Null);
            Assert.That(Shoot(new Vector3(radius + 0.02f, height * 0.5f, 0f), out _, out var outside), Is.Null);
            Assert.That(outside, Is.Null);
        }

        [TestCase(0.005f, 2f)]
        [TestCase(0.65f, 0.6f)]
        public void HeadSphere_BodyTooSmall_Throws(float radius, float height)
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => EnemyWaveSceneBuilder.HeadSphere(radius, height, out _, out _));
        }

        /// <summary>
        /// 구(캡슐 중심 기준 위치 offset, 반경 sphereRadius)가 세로 캡슐(반지름 capsuleRadius, 중심에서 위아래 끝까지 halfHeight)
        /// 안에 통째로 드는지.
        /// </summary>
        private static bool SphereInsideCapsule(Vector3 offset, float sphereRadius, float capsuleRadius, float halfHeight)
        {
            // 구 중심에서 캡슐 축 선분까지의 거리에 구 반경을 더해 캡슐 반지름을 넘지 않으면 안이다.
            var segmentHalf = Mathf.Max(0f, halfHeight - capsuleRadius);
            var along = Mathf.Max(0f, Mathf.Abs(offset.y) - segmentHalf);
            var axisDistance = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z + along * along);
            return axisDistance + sphereRadius <= capsuleRadius + 1e-4f;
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
