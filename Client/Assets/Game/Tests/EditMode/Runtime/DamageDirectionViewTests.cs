using Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Utils;

namespace Game.Runtime.Tests
{
    // 쓰러뜨린 피해의 방향(#267)이 뷰(IUnitView.DownedDirection)까지 가는지, 플레이어 사격이 사격 방향을 채우는지.
    public class DamageDirectionViewTests
    {
        private static readonly Vector3 Away = new Vector3(3000f, 0f, -3000f);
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

        private Unit CreateUnit(Team team, Vector3 position, int health = 100)
        {
            return registry.Create(new UnitDefinition(health, false, false, 0f, RevivePointRule.DownedPosition, 1f), team,
                position.ToNumerics());
        }

        [Test]
        public void CoreUnitView_DownedDirection_IsReadyWhenDownedFires()
        {
            var unit = CreateUnit(Team.Player, Vector3.zero);
            var view = new CoreUnitView(unit);
            Assert.That(view.DownedDirection, Is.EqualTo(Vector3.zero));

            Vector3? seen = null;
            view.Downed += () => seen = view.DownedDirection;
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack, null, new System.Numerics.Vector3(3f, 0f, 4f)));

            Assert.That(seen.HasValue, Is.True);
            Assert.That(seen.Value, Is.EqualTo(new Vector3(0.6f, 0f, 0.8f)).Using(new Vector3EqualityComparer(1e-5f)));

            // 방향 없는 피해로 쓰러지면 0이다.
            unit.Revive(System.Numerics.Vector3.Zero, 100);
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
            Assert.That(view.DownedDirection, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void PlayerWeapon_Shot_DamagesAlongTheShotDirection()
        {
            var player = objects.NewGameObject("Player");
            player.transform.position = Away;
            player.AddComponent<UnitLink>();
            var weapon = player.AddComponent<PlayerWeapon>();
            var camera = objects.NewGameObject("Camera").AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(Away + Vector3.up * 1.6f, Quaternion.LookRotation(Vector3.right));
            FeedbackTestObjects.Set(weapon, "viewCamera", camera);
            var owner = CreateUnit(Team.Player, Away);
            player.GetComponent<UnitLink>().Bind(owner);
            var attack = new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f));
            weapon.SetAttack(attack);

            var target = CreateUnit(Team.Enemy, Away + Vector3.right * 5f, health: 10);
            var targetObject = objects.NewGameObject("Target");
            targetObject.transform.position = Away + Vector3.right * 5f + Vector3.up * 1.6f;
            targetObject.AddComponent<BoxCollider>();
            targetObject.AddComponent<UnitLink>().Bind(target);
            Physics.SyncTransforms();

            weapon.Shoot(attack);

            Assert.That(target.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(Vector3.Angle(target.DownedDirection.ToUnity(), Vector3.right), Is.LessThan(0.5f));
            Assert.That(target.DownedDirection.ToUnity().magnitude, Is.EqualTo(1f).Within(1e-4f));
        }
    }
}
