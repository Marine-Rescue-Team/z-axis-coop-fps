using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // EditMode에서는 OnGUI가 불리지 않는다. 숨김 판단(IsVisible)과 선 간격 계산(SpreadGap, CurrentGap)을 직접 본다.
    public class PlayerCrosshairTests
    {
        private FeedbackTestObjects objects;
        private UnitRegistry registry;
        private PlayerWeapon weapon;
        private PlayerCrosshair crosshair;
        private Camera viewCamera;
        private Unit owner;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
            registry = new UnitRegistry();

            var player = objects.NewGameObject("Player");
            weapon = player.AddComponent<PlayerWeapon>();
            crosshair = player.AddComponent<PlayerCrosshair>();
            var cameraObject = new GameObject("Camera");
            cameraObject.transform.SetParent(player.transform);
            viewCamera = cameraObject.AddComponent<Camera>();
            viewCamera.fieldOfView = 60f;
            FeedbackTestObjects.Set(crosshair, "viewCamera", viewCamera);
            FeedbackTestObjects.Set(crosshair, "baseGap", 4f);

            owner = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            player.GetComponent<UnitLink>().Bind(owner);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void SpreadGap_NoSpread_IsBaseGap()
        {
            Assert.That(PlayerCrosshair.SpreadGap(0f, 60f, 1080f, 4f), Is.EqualTo(4f));
            Assert.That(PlayerCrosshair.SpreadGap(-1f, 60f, 1080f, 4f), Is.EqualTo(4f));
            Assert.That(PlayerCrosshair.SpreadGap(float.NaN, 60f, 1080f, 4f), Is.EqualTo(4f));
        }

        [Test]
        public void SpreadGap_UnknownFovOrScreen_IsBaseGap()
        {
            Assert.That(PlayerCrosshair.SpreadGap(2f, 0f, 1080f, 4f), Is.EqualTo(4f));
            Assert.That(PlayerCrosshair.SpreadGap(2f, 60f, 0f, 4f), Is.EqualTo(4f));
        }

        [Test]
        public void SpreadGap_SpreadEqualToHalfFov_ReachesScreenEdge()
        {
            // 퍼짐이 세로 시야각의 절반이면 퍼짐 원이 화면 위아래 끝(중앙에서 화면 높이의 절반)에 닿는다.
            Assert.That(PlayerCrosshair.SpreadGap(30f, 60f, 1000f, 4f), Is.EqualTo(4f + 500f).Within(1e-2f));
        }

        [Test]
        public void SpreadGap_MatchesProjectedConeRadius()
        {
            var expected = 4f + Mathf.Tan(1.5f * Mathf.Deg2Rad) / Mathf.Tan(30f * Mathf.Deg2Rad) * 540f;
            Assert.That(PlayerCrosshair.SpreadGap(1.5f, 60f, 1080f, 4f), Is.EqualTo(expected).Within(1e-3f));
        }

        [Test]
        public void SpreadGap_GrowsWithSpread_AndStaysFiniteAtHugeSpread()
        {
            var small = PlayerCrosshair.SpreadGap(0.5f, 60f, 1080f, 4f);
            var large = PlayerCrosshair.SpreadGap(1.5f, 60f, 1080f, 4f);
            Assert.That(large, Is.GreaterThan(small));
            Assert.That(small, Is.GreaterThan(4f));
            Assert.That(float.IsInfinity(PlayerCrosshair.SpreadGap(90f, 60f, 1080f, 4f)), Is.False);
        }

        [Test]
        public void CurrentGap_SpreadsWhileFiring_AndClosesAfterRecovery()
        {
            var spread = new AttackSpread(0.5f, 2f, 0.1f, 10f);
            var attack = new Attack(owner, new AttackDefinition(10, 0.01f, 60f, 30, 2f, spread));
            weapon.SetAttack(attack);
            Assert.That(crosshair.CurrentGap(1080f), Is.EqualTo(4f));

            for (var i = 0; i < 3; i++)
            {
                attack.Tick(0.01f);
                Assert.That(attack.TryFire(), Is.True);
            }

            var firing = crosshair.CurrentGap(1080f);
            Assert.That(firing, Is.EqualTo(PlayerCrosshair.SpreadGap(1.5f, 60f, 1080f, 4f)).Within(1e-3f));

            attack.Tick(1f);
            Assert.That(attack.CurrentSpread, Is.EqualTo(0f));
            Assert.That(crosshair.CurrentGap(1080f), Is.EqualTo(4f));
        }

        [Test]
        public void IsVisible_WithAliveOwner()
        {
            weapon.SetAttack(new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f)));

            Assert.That(crosshair.IsVisible, Is.True);
        }

        [Test]
        public void IsVisible_NoAttack_IsFalse()
        {
            // Awake가 불리지 않아 PlayerWeapon이 스스로 Attack을 만들지 않았다.
            Assert.That(weapon.Attack, Is.Null);
            Assert.That(crosshair.IsVisible, Is.False);
            Assert.That(crosshair.CurrentGap(1080f), Is.EqualTo(4f));
        }

        [Test]
        public void IsVisible_OwnerDowned_IsFalse_AndBackAfterRevive()
        {
            weapon.SetAttack(new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f)));

            owner.TakeDamage(new DamageInfo(owner.CurrentHealth, DamageKind.NormalAttack));
            Assert.That(owner.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(crosshair.IsVisible, Is.False);

            owner.Revive(System.Numerics.Vector3.Zero, owner.MaxHealth);
            Assert.That(crosshair.IsVisible, Is.True);
        }

        [Test]
        public void IsVisible_WeaponDisabled_IsFalse()
        {
            // 판이 끝나면(승리·패배) EmberPlayer가 무기를 끈다.
            weapon.SetAttack(new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f)));

            weapon.enabled = false;
            Assert.That(crosshair.IsVisible, Is.False);

            weapon.enabled = true;
            Assert.That(crosshair.IsVisible, Is.True);
        }

        [Test]
        public void IsVisible_OwnerRemoved_IsFalse()
        {
            weapon.SetAttack(new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f)));

            owner.Remove();
            Assert.That(crosshair.IsVisible, Is.False);
        }
    }
}
