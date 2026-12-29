using System;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>컨베이어의 단계(#360): 대기 → 가동 → 재사용 대기.</summary>
    public class ConveyorTests
    {
        private Conveyor conveyor;
        private UnitRegistry registry;
        private Unit player;

        [SetUp]
        public void SetUp()
        {
            conveyor = new Conveyor(new ConveyorSettings(8f, 20f, 3f));
            registry = new UnitRegistry();
            player = registry.Create(Define(), Team.Player, default);
        }

        [Test]
        public void PlayerShot_RunsIt_ThenItCoolsDown_AndCanBeUsedAgain()
        {
            conveyor.Tick(100f);
            Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Ready));
            for (var i = 0; i < 2; i++)
            {
                Hit(player, DamageKind.NormalAttack);
                Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Running));

                // 도는 중에 또 맞아도 시간이 늘지 않는다.
                conveyor.Tick(7f);
                Hit(player, DamageKind.NormalAttack);
                conveyor.Tick(1f);
                Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Cooldown));

                conveyor.Tick(19f);
                Hit(player, DamageKind.NormalAttack);
                Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Cooldown));
                conveyor.Tick(1f);
                Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Ready));
            }
        }

        [Test]
        public void OnlyAPlayersNormalAttack_StartsIt()
        {
            Hit(null, DamageKind.NormalAttack);
            Hit(registry.Create(Define(), Team.Enemy, default), DamageKind.NormalAttack);
            Hit(player, DamageKind.Skill);
            Hit(player, DamageKind.TerrainDevice);
            Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Ready));
        }

        [Test]
        public void Reset_MakesItReady()
        {
            Hit(player, DamageKind.NormalAttack);
            conveyor.Reset();
            Assert.That(conveyor.State, Is.EqualTo(ConveyorState.Ready));
        }

        [Test]
        public void Settings_RejectBadValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ConveyorSettings(0f, 20f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new ConveyorSettings(8f, 20f, float.NaN));
        }

        private void Hit(Unit attacker, DamageKind kind)
        {
            conveyor.TakeDamage(new DamageInfo(1, kind, attacker));
        }

        private static UnitDefinition Define()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }
    }
}
