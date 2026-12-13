using System;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using NumericsVector3 = System.Numerics.Vector3;

namespace Game.Hud.Tests
{
    public class HudReadoutTests
    {
        private static UnitDefinition PlayerDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.TeamRevivePoint, reviveHealthRatio: 1f);
        }

        private static WaveDefinition Wave(float startTime, int count = 0, float startDelay = 0f)
        {
            return count == 0
                ? new WaveDefinition(startTime, Array.Empty<WaveSpawnEntry>())
                : new WaveDefinition(startTime, new[] { new WaveSpawnEntry("dummy", 0, count, 0f, startDelay) });
        }

        private static void Hit(IDamageable target, int amount)
        {
            target.TakeDamage(new DamageInfo(amount, DamageKind.NormalAttack));
        }

        // HUD는 코어 객체 대신 읽기 전용 뷰를 받는다(#192). 코어 객체로 채운 뷰를 넘긴다.
        private static HudReadout From(Match match, Unit player, WaveRunner waves)
        {
            return HudReadout.From(match != null ? new CoreGateView(match.Base) : null,
                player != null ? new CoreUnitView(player) : null,
                waves != null ? new CoreWaveView(waves) : null);
        }

        [Test]
        public void From_NewMatch_ShowsFullPlayerAndBase()
        {
            var match = new Match(2500);
            var player = match.AddPlayer(PlayerDefinition(), NumericsVector3.Zero);

            var readout = From(match, player, null);

            Assert.That(readout.Player.Visible, Is.True);
            Assert.That(readout.Player.Current, Is.EqualTo(100));
            Assert.That(readout.Player.Max, Is.EqualTo(100));
            Assert.That(readout.Player.Ratio, Is.EqualTo(1f));
            Assert.That(readout.PlayerDowned, Is.False);
            Assert.That(readout.Base.Visible, Is.True);
            Assert.That(readout.Base.Current, Is.EqualTo(2500));
            Assert.That(readout.Base.Max, Is.EqualTo(2500));
            Assert.That(readout.Base.Ratio, Is.EqualTo(1f));
        }

        [Test]
        public void From_DamagedPlayer_ShowsRemainingHealth()
        {
            var match = new Match(2500);
            var player = match.AddPlayer(PlayerDefinition(), NumericsVector3.Zero);
            match.Start();

            Hit(player, 15);
            var readout = From(match, player, null);

            Assert.That(readout.Player.Current, Is.EqualTo(85));
            Assert.That(readout.Player.Max, Is.EqualTo(100));
            Assert.That(readout.Player.Ratio, Is.EqualTo(0.85f).Within(1e-6f));
            Assert.That(readout.PlayerDowned, Is.False);
        }

        [Test]
        public void From_DownedPlayer_ShowsDownedWithEmptyBar()
        {
            var match = new Match(2500);
            var player = match.AddPlayer(PlayerDefinition(), NumericsVector3.Zero);
            match.Start();

            Hit(player, 150);
            var readout = From(match, player, null);

            Assert.That(readout.Player.Visible, Is.True);
            Assert.That(readout.PlayerDowned, Is.True);
            Assert.That(readout.Player.Current, Is.Zero);
            Assert.That(readout.Player.Ratio, Is.Zero);
        }

        [Test]
        public void From_NullPlayer_HidesPlayer()
        {
            var readout = From(new Match(2500), null, null);

            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.PlayerDowned, Is.False);
            Assert.That(readout.Base.Visible, Is.True);
        }

        [Test]
        public void From_RemovedPlayer_HidesPlayer()
        {
            var match = new Match(2500);
            var player = match.AddPlayer(PlayerDefinition(), NumericsVector3.Zero);
            match.Start();

            match.RemovePlayer(player);
            var readout = From(match, player, null);

            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.PlayerDowned, Is.False);
        }

        [Test]
        public void From_NullMatch_HidesBase()
        {
            var readout = From(null, null, null);

            Assert.That(readout.Base.Visible, Is.False);
            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void From_DamagedBase_ShowsRemainingDurability()
        {
            var match = new Match(2500);
            match.Start();

            Hit(match.Base, 150);
            var readout = From(match, null, null);

            Assert.That(readout.Base.Current, Is.EqualTo(2350));
            Assert.That(readout.Base.Max, Is.EqualTo(2500));
            Assert.That(readout.Base.Ratio, Is.EqualTo(0.94f).Within(1e-6f));
        }

        [Test]
        public void From_DestroyedBase_ShowsZero()
        {
            var match = new Match(2500);
            match.Start();

            Hit(match.Base, 9999);
            var readout = From(match, null, null);

            Assert.That(readout.Base.Visible, Is.True);
            Assert.That(readout.Base.Current, Is.Zero);
            Assert.That(readout.Base.Ratio, Is.Zero);
        }

        [Test]
        public void From_NullWaveRunner_HidesWave()
        {
            var readout = From(new Match(2500), null, null);

            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void From_RoundWithoutWaves_HidesWave()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(10f, 1, Array.Empty<WaveDefinition>()));

            var readout = From(null, null, runner);

            Assert.That(runner.WaveCount, Is.Zero);
            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void From_BeforeFirstWave_ShowsReady()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(10f, 1, new[] { Wave(1f), Wave(2f), Wave(3f) }));

            var wave = From(null, null, runner).Wave;

            Assert.That(wave.Visible, Is.True);
            Assert.That(wave.IsBeforeFirstWave, Is.True);
            Assert.That(wave.Number, Is.Zero);
            Assert.That(wave.Count, Is.EqualTo(3));
            Assert.That(wave.Cycle, Is.Zero);
        }

        [Test]
        public void From_DuringWaves_ShowsStartedWaveNumber()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(10f, 1, new[] { Wave(1f), Wave(2f), Wave(3f) }));

            runner.Tick(1.5f);
            var wave = From(null, null, runner).Wave;

            Assert.That(wave.IsBeforeFirstWave, Is.False);
            Assert.That(wave.Number, Is.EqualTo(1));
            Assert.That(wave.Count, Is.EqualTo(3));
        }

        [Test]
        public void From_LastWaveAndAfterFinish_ShowsLastWaveNumber()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(10f, 1,
                new[] { Wave(1f), Wave(2f), Wave(3f, count: 1, startDelay: 2f) }));

            runner.Tick(3.5f);
            Assert.That(runner.IsFinished, Is.False);
            var last = From(null, null, runner).Wave;

            runner.Tick(5f);
            Assert.That(runner.IsFinished, Is.True);
            var finished = From(null, null, runner).Wave;

            Assert.That(last.Number, Is.EqualTo(3));
            Assert.That(last.Count, Is.EqualTo(3));
            Assert.That(finished.Number, Is.EqualTo(3));
            Assert.That(finished.Count, Is.EqualTo(3));
            Assert.That(finished.Cycle, Is.Zero);
        }

        [Test]
        public void From_RepeatedCycle_ShowsCycleAndRestartsWaveNumber()
        {
            var runner = new WaveRunner(new RoundWaveDefinition(10f, 1, new[] { Wave(1f), Wave(2f) })) { Repeat = true };

            // 두 웨이브가 끝나면 2초에서 다음 회차로 넘어가고, 남은 0.5초가 새 회차에 남는다.
            runner.Tick(2.5f);
            var ready = From(null, null, runner).Wave;
            runner.Tick(0.6f);
            var first = From(null, null, runner).Wave;

            Assert.That(ready.Cycle, Is.EqualTo(1));
            Assert.That(ready.IsBeforeFirstWave, Is.True);
            Assert.That(first.Cycle, Is.EqualTo(1));
            Assert.That(first.Number, Is.EqualTo(1));
            Assert.That(first.Count, Is.EqualTo(2));
        }

        [TestCase(50, 100, 0.5f)]
        [TestCase(150, 100, 1f)]
        [TestCase(-5, 100, 0f)]
        [TestCase(5, 0, 0f)]
        [TestCase(5, -10, 0f)]
        public void Ratio_ClampsToZeroToOneAndGuardsNonPositiveMax(int current, int max, float expected)
        {
            Assert.That(HudReadout.Ratio(current, max), Is.EqualTo(expected));
        }

        [Test]
        public void HudWave_ClampsNumberIntoCount()
        {
            var wave = new HudWave(7, 3, -1);

            Assert.That(wave.Number, Is.EqualTo(3));
            Assert.That(wave.Count, Is.EqualTo(3));
            Assert.That(wave.Cycle, Is.Zero);
        }
    }
}
