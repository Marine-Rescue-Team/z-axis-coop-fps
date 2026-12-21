using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 사격의 몸 판정(#237): 유닛의 CharacterController는 물리 모양(약 0.8배)이 아니라 선언된 캡슐로 맞는다(PlayerWeapon.FindHit, BodyHitShape).
    /// 에디트 모드에서는 CharacterController가 물리 레이캐스트에 잡히지 않으므로, 여기서 맞는 몸은 모두 선언된 캡슐 계산에서 나온다.
    /// 적은 배불뚝이와 같은 몸: 반지름 0.65, 높이 1.9, 중심 0.95(발이 원점, 꼭대기 1.9).
    /// </summary>
    public class BodyHitShapeTests
    {
        private const float Radius = 0.65f;
        private const float Height = 1.9f;
        private const float RayLength = 200f;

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

        private UnitLink CreateUnit(string name, Vector3 position, Team team = Team.Enemy, Transform parent = null)
        {
            var root = objects.NewGameObject(name);
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            root.transform.position = position;
            var body = root.AddComponent<CharacterController>();
            body.radius = Radius;
            body.height = Height;
            body.center = new Vector3(0f, Height * 0.5f, 0f);
            var link = root.AddComponent<UnitLink>();
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            link.Bind(registry.Create(definition, team, position.ToNumerics()));
            Physics.SyncTransforms();
            return link;
        }

        private bool Fire(Ray ray, out Collider collider, out Vector3 point, out float distance)
        {
            return PlayerWeapon.FindHit(ray, RayLength, Physics.DefaultRaycastLayers, shooter, hits, out collider,
                out point, out distance);
        }

        // 원점 (x, y, 0)에서 +z로 쏜다.
        private Collider FireForward(float x, float y)
        {
            Fire(new Ray(new Vector3(x, y, 0f), Vector3.forward), out var collider, out _, out _);
            return collider;
        }

        [Test]
        public void Top_OfDeclaredCapsule_Hits_AboveTop_Misses()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var body = link.GetComponent<CharacterController>();

            // 물리 모양의 꼭대기(약 1.72m)보다 위, 보이는 몸의 꼭대기(1.9m) 바로 아래.
            Assert.That(FireForward(0f, 1.88f), Is.SameAs(body));
            Assert.That(FireForward(0f, 1.92f), Is.Null);
        }

        [Test]
        public void SideEdge_OfDeclaredCapsule_Hits_Outside_Misses()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var body = link.GetComponent<CharacterController>();

            // 물리 모양의 반지름(약 0.5m)보다 바깥, 보이는 몸의 가장자리(0.65m) 바로 안.
            Assert.That(FireForward(0.63f, 0.95f), Is.SameAs(body));
            Assert.That(FireForward(-0.63f, 0.95f), Is.SameAs(body));
            Assert.That(FireForward(0.67f, 0.95f), Is.Null);
            // 위쪽 반구의 둥근 모서리 바깥(축에서 0.6m, 반구 중심 1.25m에서 위로 0.4m → 거리 0.72)은 맞지 않는다.
            Assert.That(FireForward(0.6f, 1.65f), Is.Null);
            Assert.That(FireForward(0.4f, 1.65f), Is.SameAs(body));
        }

        [Test]
        public void HitPointAndNormal_AreOnDeclaredCapsule()
        {
            CreateUnit("Enemy", new Vector3(0f, 0f, 10f));

            Assert.That(Fire(new Ray(new Vector3(0f, 0.95f, 0f), Vector3.forward), out _, out var point,
                out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(10f - Radius).Within(1e-4f));
            Assert.That(Vector3.Distance(point, new Vector3(0f, 0.95f, 10f - Radius)), Is.LessThan(1e-4f));

            // 위에서 내려 쏘면 꼭대기에 맞고 법선은 위쪽이다.
            var down = new Ray(new Vector3(0f, 5f, 10f), Vector3.down);
            Assert.That(Fire(down, out var collider, out point, out distance), Is.True);
            Assert.That(distance, Is.EqualTo(5f - Height).Within(1e-4f));
            Assert.That(BodyHitShape.Raycast((CharacterController)collider, down, RayLength, out _, out var normal),
                Is.True);
            Assert.That(Vector3.Distance(normal, Vector3.up), Is.LessThan(1e-4f));
        }

        [Test]
        public void WallInFront_BlocksBody()
        {
            CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(4f, 4f, 0.2f);
            wall.transform.position = new Vector3(0f, 1f, 5f);
            Physics.SyncTransforms();

            Assert.That(FireForward(0f, 1.88f), Is.SameAs(wall));
            Assert.That(FireForward(0.63f, 0.95f), Is.SameAs(wall));
        }

        [Test]
        public void WallJustBehindCapsuleSurface_BodyStillWins()
        {
            // 몸 표면(9.35m) 바로 뒤에 엄폐물이 있어도 레이가 먼저 들어간 몸이 맞는다.
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var wall = objects.NewGameObject("Wall").AddComponent<BoxCollider>();
            wall.size = new Vector3(4f, 4f, 0.2f);
            wall.transform.position = new Vector3(0f, 1f, 9.5f);
            Physics.SyncTransforms();

            Assert.That(FireForward(0f, 0.95f), Is.SameAs(link.GetComponent<CharacterController>()));
        }

        [Test]
        public void OverlappingEnemies_NearerOneIsHit()
        {
            CreateUnit("Far", new Vector3(0f, 0f, 10.6f));
            var near = CreateUnit("Near", new Vector3(0f, 0f, 10f));

            Assert.That(FireForward(0f, 0.95f), Is.SameAs(near.GetComponent<CharacterController>()));
            // 앞 적의 가장자리 바깥, 뒤 적의 몸 안(뒤 적이 옆으로 비켜 있다).
            var side = CreateUnit("Side", new Vector3(1f, 0f, 12f));
            Assert.That(FireForward(0.9f, 0.95f), Is.SameAs(side.GetComponent<CharacterController>()));
        }

        [Test]
        public void DownedEnemy_IsNotHit_ShotReachesEnemyBehind()
        {
            var front = CreateUnit("Front", new Vector3(0f, 0f, 10f));
            var behind = CreateUnit("Behind", new Vector3(0f, 0f, 15f));
            front.Unit.TakeDamage(new DamageInfo(front.Unit.CurrentHealth, DamageKind.NormalAttack));

            Assert.That(front.Unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(FireForward(0f, 1.88f), Is.SameAs(behind.GetComponent<CharacterController>()));
        }

        [Test]
        public void CrouchedUnit_UsesShrunkCapsule()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var body = link.GetComponent<CharacterController>();
            // 앉으면 바닥을 둔 채 높이가 줄어든다(UnitMotorDriver.ApplyCrouchShape). 꼭대기 1.4m.
            body.height = 1.4f;
            body.center = new Vector3(0f, 0.7f, 0f);

            Assert.That(FireForward(0f, 1.38f), Is.SameAs(body));
            Assert.That(FireForward(0f, 1.42f), Is.Null);
        }

        [Test]
        public void ScaledUnit_CapsuleFollowsScale()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            link.transform.localScale = new Vector3(2f, 2f, 2f);

            // 반지름 1.3, 꼭대기 3.8.
            Assert.That(FireForward(1.28f, 1.9f), Is.SameAs(link.GetComponent<CharacterController>()));
            Assert.That(FireForward(1.32f, 1.9f), Is.Null);
            Assert.That(FireForward(0f, 3.78f), Is.SameAs(link.GetComponent<CharacterController>()));
            Assert.That(FireForward(0f, 3.82f), Is.Null);
        }

        [Test]
        public void EnemyMovedThisFrame_UsesCurrentTransform()
        {
            // 물리 동기화 없이 옮긴 직후에도 지금 자리로 판정한다(#99와 같은 이유).
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            link.transform.position = new Vector3(2f, 0f, 10f);

            Assert.That(FireForward(0f, 0.95f), Is.Null);
            Assert.That(FireForward(2f, 0.95f), Is.SameAs(link.GetComponent<CharacterController>()));
        }

        [Test]
        public void OriginInsideCapsule_HitsAtZeroDistance()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 0.3f));

            Assert.That(Fire(new Ray(new Vector3(0f, 1.6f, 0f), Vector3.forward), out var collider, out var point,
                out var distance), Is.True);
            Assert.That(collider, Is.SameAs(link.GetComponent<CharacterController>()));
            Assert.That(distance, Is.Zero);
            Assert.That(point, Is.EqualTo(new Vector3(0f, 1.6f, 0f)));
        }

        [Test]
        public void ShooterOwnBody_IsNeverHit()
        {
            // 쏘는 쪽(owner)의 몸 안에서 쏴도 자기 몸은 맞지 않고 앞의 적이 맞는다.
            var self = CreateUnit("Self", Vector3.zero, Team.Player);
            shooter = self.transform;
            var enemy = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));

            Assert.That(FireForward(0f, 1.6f), Is.SameAs(enemy.GetComponent<CharacterController>()));
        }

        [Test]
        public void LayerNotInMask_IsNotHit()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            link.gameObject.layer = 2; // Ignore Raycast

            Assert.That(FireForward(0f, 0.95f), Is.Null);
        }

        [Test]
        public void UnboundOrDisabledController_IsNotADeclaredBody()
        {
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var body = link.GetComponent<CharacterController>();

            Assert.That(PlayerWeapon.UsesDeclaredBody(body, Physics.DefaultRaycastLayers), Is.True);
            body.enabled = false;
            Assert.That(PlayerWeapon.UsesDeclaredBody(body, Physics.DefaultRaycastLayers), Is.False);
            body.enabled = true;
            link.Unbind();
            Assert.That(PlayerWeapon.UsesDeclaredBody(body, Physics.DefaultRaycastLayers), Is.False);
            // 연결이 풀린 컨트롤러는 다른 콜라이더처럼 물리 모양으로만 맞는다. 선언된 꼭대기 바로 아래(1.88m)는 물리 모양(약 0.8배) 밖이다.
            Assert.That(FireForward(0f, 1.88f), Is.Null);
        }

        [Test]
        public void HeadNearTopOfDeclaredCapsule_CountsAsHead()
        {
            // 머리 구를 보이는 몸의 꼭대기 가까이(1.63, 반경 0.25 → 1.38~1.88)에 두면 꼭대기를 쏴도 머리다.
            var link = CreateUnit("Enemy", new Vector3(0f, 0f, 10f));
            var head = new GameObject("Head");
            head.transform.SetParent(link.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.63f, 0f);
            head.AddComponent<HeadHitbox>().Radius = 0.25f;

            foreach (var y in new[] { 1.86f, 1.63f, 1.42f })
            {
                var ray = new Ray(new Vector3(0f, y, 0f), Vector3.forward);
                Assert.That(Fire(ray, out var collider, out _, out var distance), Is.True, $"높이 {y}");
                Assert.That(PlayerWeapon.ResolveZone(ray, collider, distance), Is.EqualTo(HitZone.Head), $"높이 {y}");
            }

            var chest = new Ray(new Vector3(0f, 1.0f, 0f), Vector3.forward);
            Assert.That(Fire(chest, out var chestCollider, out _, out var chestDistance), Is.True);
            Assert.That(PlayerWeapon.ResolveZone(chest, chestCollider, chestDistance), Is.EqualTo(HitZone.Body));
        }

        [Test]
        public void Raycast_DirectCapsuleMath()
        {
            var bottom = new Vector3(0f, 0.5f, 0f);
            var top = new Vector3(0f, 1.5f, 0f);

            // 옆면
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f, new Ray(new Vector3(0f, 1f, -5f), Vector3.forward), 10f,
                out var distance, out var normal), Is.True);
            Assert.That(distance, Is.EqualTo(4.5f).Within(1e-4f));
            Assert.That(Vector3.Distance(normal, Vector3.back), Is.LessThan(1e-4f));
            // 아래 반구(밑에서 위로)
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f, new Ray(new Vector3(0f, -3f, 0f), Vector3.up), 10f,
                out distance, out normal), Is.True);
            Assert.That(distance, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(Vector3.Distance(normal, Vector3.down), Is.LessThan(1e-4f));
            // 최대 거리 안에 닿지 않음, 뒤쪽, 빗나감
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f, new Ray(new Vector3(0f, 1f, -5f), Vector3.forward), 4f,
                out _, out _), Is.False);
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f, new Ray(new Vector3(0f, 1f, 5f), Vector3.forward), 10f,
                out _, out _), Is.False);
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f, new Ray(new Vector3(0.6f, 1f, -5f), Vector3.forward),
                10f, out _, out _), Is.False);
            // 비스듬히 위 반구 모서리를 스치는 레이
            Assert.That(BodyHitShape.Raycast(bottom, top, 0.5f,
                new Ray(new Vector3(0f, 1.9f, -5f), Vector3.forward), 10f, out distance, out normal), Is.True);
            Assert.That(normal.y, Is.GreaterThan(0f));
            Assert.That(distance, Is.EqualTo(5f - 0.3f).Within(1e-4f));
        }
    }
}
