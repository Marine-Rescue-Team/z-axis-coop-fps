using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>다른 PC가 옮기는 엠버의 돌진(#195, EmberKit.ChargeMovedRemotely). 위치는 받은 값이라 테스트가 Position을 직접 옮긴다.</summary>
    public class EmberRemoteChargeTests
    {
        private const float Dt = 0.05f;

        private UnitRegistry registry;
        private Unit ember;
        private EmberKit kit;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            kit = new EmberKit(registry, ember, TestDefinitions.Rifle(), TestDefinitions.EmberKit(),
                () => System.Array.Empty<Hero>()) { ChargeMovedRemotely = true };
        }

        private Unit Enemy(float z)
        {
            return registry.Create(TestDefinitions.Player(), Team.Enemy, new Vector3(0f, 0f, z));
        }

        private void Tick(float seconds)
        {
            for (var t = 0f; t < seconds - 1e-4f; t += Dt)
            {
                kit.Tick(Dt);
            }
        }

        [Test]
        public void UntilTheMoverBegins_NothingIsTouched_AndTimeDoesNotRun()
        {
            var enemy = Enemy(0.5f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Tick(TestDefinitions.ChargeDuration * 1.5f);

            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(kit.IsChargeBegun);
            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(TestDefinitions.ChargeDuration, kit.CaptureSnapshot(1).Skill1.ActiveRemaining);

            // 허락을 기다리는 동안 뒤로 걸어간 자리에서 시작한다.
            ember.Position = new Vector3(0f, 0f, -1f);
            kit.BeginRemoteCharge(ember.Position);
            Tick(Dt);
            Assert.AreEqual(new Vector3(0f, 0f, -1f), kit.ChargeStart);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep, "이동은 그 PC가 한다");
            Assert.IsFalse(kit.CanJump);
        }

        [Test]
        public void PositionsArrivingInOneJump_StillTouchEveryoneOnTheWay_AndEndPushesThem()
        {
            var near = Enemy(3f);
            var last = Enemy(7f);
            var beside = registry.Create(TestDefinitions.Player(), Team.Enemy, new Vector3(5f, 0f, 4f));
            var pushed = 0;
            kit.ChargePushed += (_, _) => pushed++;
            kit.TryCharge(Vector3.UnitZ);
            kit.BeginRemoteCharge(Vector3.Zero);
            kit.Tick(Dt);
            ember.Position = new Vector3(0f, 0f, 5f);
            kit.Tick(Dt);
            Assert.IsTrue(near.IsHeld);
            Assert.IsFalse(last.IsHeld);

            // 마지막 위치와 끝 알림이 같은 프레임에 온다.
            ember.Position = new Vector3(0f, 0f, 8f);
            kit.EndRemoteCharge();
            kit.FinishCarry();
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(2, pushed);
            Assert.IsFalse(near.IsHeld);
            Assert.AreEqual(TestDefinitions.ChargeDamage, last.MaxHealth - last.CurrentHealth);
            Assert.AreEqual(beside.MaxHealth, beside.CurrentHealth);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining);
        }

        // 이동이 없는 돌진의 멈춤을 셈하다 0으로 나누지 않는다. 멈춤은 옮기는 PC가 셈하므로 끊긴 뒤에도 남지 않는다.
        [Test]
        public void BreakingACrate_KeepsTheStepFinite_AndTheRestIsMovedAfterDisconnect()
        {
            kit.TryCharge(Vector3.UnitZ);
            kit.BeginRemoteCharge(Vector3.Zero);
            Tick(0.1f);
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(1), 0f));
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
            Tick(0.1f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);

            kit.ChargeMovedRemotely = false;
            var distance = 0f;
            for (var i = 0; i < 20; i++)
            {
                kit.Tick(Dt);
                distance += kit.ChargeStep.Length();
            }

            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - 0.2f), distance, 1e-2f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MoverNeverReportsTheEnd_ChargeEndsByItself(bool begun)
        {
            var enemy = Enemy(1f);
            kit.TryCharge(Vector3.UnitZ);
            if (begun)
            {
                kit.BeginRemoteCharge(Vector3.Zero);
            }

            Tick(TestDefinitions.ChargeDuration + EmberKit.RemoteChargeSlack - Dt * 2f);
            Assert.IsTrue(kit.IsCharging);
            Tick(Dt * 4f);
            Assert.IsFalse(kit.IsCharging);
            Assert.IsFalse(enemy.IsHeld);
        }

        [TestCase(0f)]
        [TestCase(0.2f)]
        public void Disconnected_TheRestIsMovedHere_AndEndsOnTime(float movedBefore)
        {
            kit.TryCharge(Vector3.UnitZ);
            if (movedBefore > 0f)
            {
                kit.BeginRemoteCharge(Vector3.Zero);
                Tick(movedBefore);
            }

            kit.ChargeMovedRemotely = false;
            var distance = 0f;
            for (var i = 0; i < 40 && (kit.IsCharging || i == 0); i++)
            {
                kit.Tick(Dt);
                distance += kit.ChargeStep.Length();
            }

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - movedBefore), distance, 1e-2f);
        }

        [Test]
        public void ReportsWithoutACharge_OrOnALocalKit_DoNothing()
        {
            kit.BeginRemoteCharge(Vector3.Zero);
            kit.EndRemoteCharge();
            Assert.IsFalse(kit.IsCharging);
            Assert.IsFalse(kit.TryStopAtWall(-Vector3.UnitZ));

            kit.ChargeMovedRemotely = false;
            kit.TryCharge(Vector3.UnitZ);
            Assert.IsTrue(kit.IsChargeBegun);
            kit.EndRemoteCharge();
            Assert.IsTrue(kit.IsCharging, "여기서 옮기는 돌진은 보고로 끝나지 않는다");
        }
    }
}
