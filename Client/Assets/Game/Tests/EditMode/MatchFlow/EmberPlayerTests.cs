using Game.Core;
using Game.Data;
using Game.Runtime;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.MatchFlow.Tests
{
    // EditMode에서는 Awake·Start가 불리지 않는다. Attach로 붙고 Restart로 판을 만든다.
    public class EmberPlayerTests
    {
        private MatchFlowTestObjects objects;
        private MatchRunner runner;
        private EmberPlayer ember;
        private PlayerWeapon weapon;
        private EmberKitDriver kitDriver;
        private PlayerMoveInput moveInput;
        private PlayerSkillInput skillInput;
        private PlayerLook look;
        private EmberKitAsset kitAsset;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            var player = objects.NewGameObject("Ember");
            look = player.AddComponent<PlayerLook>();
            moveInput = player.AddComponent<PlayerMoveInput>();
            weapon = player.AddComponent<PlayerWeapon>();
            skillInput = player.AddComponent<PlayerSkillInput>();
            ember = player.AddComponent<EmberPlayer>();
            kitDriver = player.GetComponent<EmberKitDriver>();

            kitAsset = objects.Add(ScriptableObject.CreateInstance<EmberKitAsset>());
            MatchFlowTestObjects.Set(ember, "rifle",
                objects.Add(ScriptableObject.CreateInstance<AttackDefinitionAsset>()));
            MatchFlowTestObjects.Set(ember, "kit", kitAsset);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Attach_ThenNewMatch_BindsPlayerAndSharesOneAttack()
        {
            var changed = 0;
            ember.KitChanged += _ => changed++;
            ember.Attach(runner);
            Assert.That(ember.Kit, Is.Null);

            runner.Restart();

            Assert.That(changed, Is.EqualTo(1));
            Assert.That(ember.Kit, Is.Not.Null);
            Assert.That(ember.Match, Is.SameAs(runner.Current));
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(ember.Kit.Hero.Unit, Is.SameAs(runner.Player));
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
            Assert.That(kitDriver.Kit, Is.SameAs(ember.Kit));
        }

        [Test]
        public void Attach_WhenMatchAlreadyExists_BindsImmediately()
        {
            runner.Restart();

            ember.Attach(runner);

            Assert.That(ember.Kit, Is.Not.Null);
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
        }

        [Test]
        public void NewMatch_MovesObjectToPlayerSpawn()
        {
            ember.transform.position = new Vector3(30f, 5f, 30f);
            ember.Attach(runner);

            runner.Restart();

            var spawn = runner.Player.Position;
            Assert.That(ember.transform.position, Is.EqualTo(new Vector3(spawn.X, spawn.Y, spawn.Z)));
        }

        [Test]
        public void Frenzy_MultipliesWeaponDamageAndFireRate()
        {
            ember.Attach(runner);
            runner.Restart();
            var gauge = ember.Kit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, runner.Player));

            Assert.That(kitDriver.UseUltimate(), Is.True);

            var definition = kitAsset.ToDefinition();
            Assert.That(weapon.Attack.DamageMultiplier, Is.EqualTo(definition.FrenzyDamageMultiplier));
            Assert.That(weapon.Attack.FireRateMultiplier, Is.EqualTo(definition.FrenzyFireRateMultiplier));
        }

        [Test]
        public void HornCall_MultipliesWeaponReloadSpeed()
        {
            ember.Attach(runner);
            runner.Restart();

            Assert.That(kitDriver.UseSkill2(), Is.True);

            Assert.That(weapon.Attack.ReloadSpeedMultiplier,
                Is.EqualTo(kitAsset.ToDefinition().HornCallReloadSpeedMultiplier));
        }

        [Test]
        public void WeaponHit_ChargesGauge()
        {
            ember.Attach(runner);
            runner.Restart();
            var enemyDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var enemy = runner.Current.Registry.Create(enemyDefinition, Team.Enemy, default);

            Assert.That(weapon.Attack.ApplyHit(enemy, 1f), Is.EqualTo(AttackHitResult.Applied));

            Assert.That(ember.Kit.Hero.Gauge.Current, Is.EqualTo(weapon.Attack.Definition.Damage));
        }

        [Test]
        public void MatchEnded_DisablesActionInput_KeepsLook_RestartEnablesAndResetsKit()
        {
            ember.Attach(runner);
            runner.Restart();
            var firstKit = ember.Kit;
            var gauge = firstKit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, runner.Player));

            var match = runner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.CurrentDurability, DamageKind.NormalAttack));

            Assert.That(match.IsEnded, Is.True);
            Assert.That(moveInput.enabled, Is.False);
            Assert.That(weapon.enabled, Is.False);
            Assert.That(skillInput.enabled, Is.False);
            Assert.That(kitDriver.enabled, Is.False);
            Assert.That(look.enabled, Is.True);

            runner.Restart();

            Assert.That(moveInput.enabled, Is.True);
            Assert.That(weapon.enabled, Is.True);
            Assert.That(skillInput.enabled, Is.True);
            Assert.That(kitDriver.enabled, Is.True);
            Assert.That(ember.Kit, Is.Not.SameAs(firstKit));
            Assert.That(ember.Kit.Hero.Gauge.Current, Is.Zero);
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
        }

        [Test]
        public void OldMatchEnding_AfterRestart_DoesNotDisableInput()
        {
            ember.Attach(runner);
            runner.Restart();
            var oldMatch = runner.Current;
            runner.Restart();

            oldMatch.Base.TakeDamage(new DamageInfo(oldMatch.Base.CurrentDurability, DamageKind.NormalAttack));

            Assert.That(weapon.enabled, Is.True);
            Assert.That(moveInput.enabled, Is.True);
        }

        [Test]
        public void KitAssetMissingOnRestart_ClearsKit_ButStillBindsPlayer()
        {
            ember.Attach(runner);
            runner.Restart();
            Assert.That(kitDriver.UseSkill2(), Is.True);
            var changed = 0;
            ember.KitChanged += e => changed++;
            MatchFlowTestObjects.Set(ember, "kit", null);
            LogAssert.Expect(LogType.Error, new Regex("EmberPlayer"));

            runner.Restart();

            Assert.That(changed, Is.EqualTo(1));
            Assert.That(ember.Kit, Is.Null);
            Assert.That(kitDriver.Kit, Is.Null);
            Assert.That(kitDriver.UseSkill2(), Is.False);
            Assert.That(ember.Match, Is.SameAs(runner.Current));
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(ember.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(weapon.enabled, Is.True);
        }
    }
}
