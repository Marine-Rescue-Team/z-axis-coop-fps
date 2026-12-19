using System;
using System.Reflection;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 코어 객체로 채우는 읽기 전용 뷰(#192)가 값과 사건을 그대로 넘기는지, 연결 컴포넌트가 새로 이을 때마다 새 뷰를 주는지 본다.
    public class CoreViewTests
    {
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

        private Unit NewUnit()
        {
            return registry.Create(FeedbackTestObjects.UnitDefinition(reviveInvincibleDuration: 3f), Team.Player,
                System.Numerics.Vector3.Zero);
        }

        private static DamageInfo Damage(int amount)
        {
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        [Test]
        public void UnitView_ReadsUnitValues()
        {
            var unit = NewUnit();
            var view = new CoreUnitView(unit);

            unit.TakeDamage(Damage(30));
            unit.Stun(2f);
            var hold = unit.Hold();

            Assert.That(view.CurrentHealth, Is.EqualTo(70));
            Assert.That(view.MaxHealth, Is.EqualTo(100));
            Assert.That(view.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(view.StunRemaining, Is.EqualTo(unit.StunRemaining));
            Assert.That(view.StunRemaining, Is.GreaterThan(0f));
            Assert.That(view.IsHeld, Is.True);

            hold.End();
            unit.TakeDamage(Damage(1000));
            Assert.That(view.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(view.IsHeld, Is.False);

            unit.Revive(System.Numerics.Vector3.Zero, 50);
            Assert.That(view.IsInvincible, Is.True);
            Assert.That(view.IsRemoved, Is.False);

            unit.Remove();
            Assert.That(view.IsRemoved, Is.True);
        }

        [Test]
        public void UnitView_ForwardsEvents_UntilLastHandlerLeaves()
        {
            var unit = NewUnit();
            var view = new CoreUnitView(unit);
            var damaged = 0;
            var downed = 0;
            var revived = 0;
            Action onDamaged = () => damaged++;
            Action onDowned = () => downed++;
            Action onRevived = () => revived++;
            view.Damaged += onDamaged;
            view.Downed += onDowned;
            view.Revived += onRevived;

            unit.TakeDamage(Damage(1000));
            unit.Revive(System.Numerics.Vector3.Zero, 100);
            Assert.That((damaged, downed, revived), Is.EqualTo((1, 1, 1)));

            view.Damaged -= onDamaged;
            view.Downed -= onDowned;
            view.Revived -= onRevived;
            registry.Tick(10f);
            unit.TakeDamage(Damage(1000));
            unit.Revive(System.Numerics.Vector3.Zero, 100);

            Assert.That((damaged, downed, revived), Is.EqualTo((1, 1, 1)), "구독을 모두 끊으면 더 넘기지 않는다");
        }

        [Test]
        public void UnitLink_View_NewViewPerBind_NullAfterUnbind()
        {
            var link = objects.NewGameObject("Unit").AddComponent<UnitLink>();
            Assert.That(link.View, Is.Null);

            var first = NewUnit();
            link.Bind(first);
            var firstView = link.View;
            var firstDamaged = 0;
            firstView.Damaged += () => firstDamaged++;
            first.TakeDamage(Damage(10));

            var second = NewUnit();
            second.TakeDamage(Damage(40));
            link.Bind(second);

            Assert.That(firstDamaged, Is.EqualTo(1));
            Assert.That(link.View, Is.Not.SameAs(firstView));
            Assert.That(link.View.CurrentHealth, Is.EqualTo(60));

            link.Unbind();
            Assert.That(link.View, Is.Null);
        }

        [Test]
        public void GateView_ReadsGateAndForwardsEvents_GateLinkRebinds()
        {
            var link = objects.NewGameObject("Gate").AddComponent<GateLink>();
            var gate = new Gate(Team.Player, 100);
            link.Bind(gate);
            var view = link.View;
            var damaged = 0;
            var destroyed = 0;
            view.Damaged += () => damaged++;
            view.Destroyed += () => destroyed++;

            gate.TakeDamage(Damage(40));
            Assert.That(view.CurrentDurability, Is.EqualTo(60));
            Assert.That(view.MaxDurability, Is.EqualTo(100));
            Assert.That(view.IsDestroyed, Is.False);

            gate.TakeDamage(Damage(100));
            Assert.That(view.IsDestroyed, Is.True);
            Assert.That((damaged, destroyed), Is.EqualTo((2, 1)));

            link.Bind(new Gate(Team.Player, 200));
            Assert.That(link.View, Is.Not.SameAs(view));
            Assert.That(link.View.CurrentDurability, Is.EqualTo(200));

            link.Unbind();
            Assert.That(link.View, Is.Null);
        }

        [Test]
        public void DestructibleView_ForwardsEvents_NewViewOnResetNew()
        {
            var link = objects.NewGameObject("Crate").AddComponent<DestructibleLink>();
            link.ResetNew();
            var view = link.View;
            var damaged = 0;
            var broken = 0;
            view.Damaged += () => damaged++;
            view.Broken += () => broken++;

            link.Destructible.TakeDamage(Damage(10));
            link.Destructible.TakeDamage(Damage(1000));
            Assert.That((damaged, broken), Is.EqualTo((2, 1)));

            link.ResetNew();
            Assert.That(link.View, Is.Not.Null);
            Assert.That(link.View, Is.Not.SameAs(view));

            link.Unbind();
            Assert.That(link.View, Is.Null);
        }

        [Test]
        public void WaveView_ReadsRunner()
        {
            var round = new RoundWaveDefinition(60f, 1, new[]
            {
                new WaveDefinition(1f, Array.Empty<WaveSpawnEntry>()),
                new WaveDefinition(2f, Array.Empty<WaveSpawnEntry>()),
            });
            var runner = new WaveRunner(round);
            var view = new CoreWaveView(runner);
            Assert.That((view.CurrentWave, view.WaveCount, view.Cycle), Is.EqualTo((0, 2, 0)));

            runner.Tick(1.5f);
            Assert.That(view.CurrentWave, Is.EqualTo(1));
        }

        [Test]
        public void RoundView_ReadsFlow_AndNormalElapsedOnlyInNormalSection()
        {
            var waves = new RoundWaveDefinition(60f, 1, new[] { new WaveDefinition(10f, Array.Empty<WaveSpawnEntry>()) });
            var flow = new RoundFlow(new[]
            {
                new RoundPlan(waves, Array.Empty<BossSpawn>()),
                new RoundPlan(waves, Array.Empty<BossSpawn>()),
            });
            var view = new CoreRoundView(flow);
            Assert.That((view.Round, view.RoundCount, view.Section, view.NormalElapsed),
                Is.EqualTo((1, 2, RoundSection.Normal, 0f)));

            flow.Tick(1.5f);
            Assert.That(view.NormalElapsed, Is.EqualTo(1.5f));

            flow.SkipSection();
            Assert.That((view.Section, view.NormalElapsed), Is.EqualTo((RoundSection.Boss, 0f)));
            flow.SkipSection();
            Assert.That((view.Round, view.Section, view.NormalElapsed), Is.EqualTo((1, RoundSection.Transition, 0f)));

            // 다음 라운드의 일반 구간은 0부터 다시 잰다.
            flow.SkipSection();
            Assert.That((view.Round, view.Section, view.NormalElapsed), Is.EqualTo((2, RoundSection.Normal, 0f)));
            flow.Tick(0.5f);
            Assert.That(view.NormalElapsed, Is.EqualTo(0.5f));
        }

        [Test]
        public void WeaponView_FollowsPlayerWeaponAttack()
        {
            var player = objects.NewGameObject("Player");
            var weapon = player.AddComponent<PlayerWeapon>();
            var owner = NewUnit();
            player.GetComponent<UnitLink>().Bind(owner);
            Assert.That(weapon.View, Is.Null);

            var attack = new Attack(owner, new AttackDefinition(10, 0.1f, 60f, 30, 2f));
            weapon.SetAttack(attack);
            var view = weapon.View;
            Assert.That(view, Is.Not.Null);
            Assert.That(view.IsReloading, Is.EqualTo(attack.IsReloading));
            Assert.That(view.CurrentSpread, Is.EqualTo(attack.CurrentSpread));
        }

        [Test]
        public void EmberKitView_ForwardsWallHitWithoutUnit_AndClearsOnUnbind()
        {
            var player = objects.NewGameObject("Player");
            var driver = player.AddComponent<EmberKitDriver>();
            var motor = player.AddComponent<UnitMotorDriver>();
            var unit = NewUnit();
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f);
            var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => Array.Empty<Hero>());
            driver.Bind(kit, motor);
            var view = driver.View;
            Assert.That(view, Is.Not.Null);
            Assert.That(view.IsCharging, Is.False);
            Assert.That(view.HornCallRadius, Is.EqualTo(6f));
            Assert.That(view.IsHornCallCasting, Is.False);
            Assert.That(view.IsHornCallActive, Is.False);
            Assert.That(view.IsFrenzyActive, Is.False);

            var hits = 0;
            Vector3 hitPoint = default;
            Vector3 hitNormal = default;
            Action<Vector3, Vector3> onHit = (point, normal) =>
            {
                hits++;
                hitPoint = point;
                hitNormal = normal;
            };
            view.ChargeWallHit += onHit;
            RaiseDriverWallHit(driver, unit, new Vector3(1f, 2f, 3f), Vector3.back);
            Assert.That(hits, Is.EqualTo(1));
            Assert.That(hitPoint, Is.EqualTo(new Vector3(1f, 2f, 3f)));
            Assert.That(hitNormal, Is.EqualTo(Vector3.back));

            view.ChargeWallHit -= onHit;
            Assert.That(DriverWallHitHandler(driver), Is.Null, "구독을 모두 끊으면 드라이버 이벤트에서도 떨어진다");

            driver.Unbind();
            Assert.That(driver.View, Is.Null);
        }

        [Test]
        public void EmberKitView_HornCall_CastingUntilDriverRelease_ThenActive()
        {
            var player = objects.NewGameObject("Player");
            var driver = player.AddComponent<EmberKitDriver>();
            var motor = player.AddComponent<UnitMotorDriver>();
            var unit = NewUnit();
            var definition = new EmberKitDefinition(100, 0f,
                new AbilityDefinition(5f, 0.5f), 10f, 1f, 2f, 0.2f, 0,
                new AbilityDefinition(30f, 5f), 1.5f, 1.5f, false,
                new AbilityDefinition(10f, 4f), 1.3f, 1.3f, 6f, hornCallWindUp: 1f);
            var kit = new EmberKit(registry, unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f), definition,
                () => Array.Empty<Hero>());
            driver.Bind(kit, motor);
            var view = driver.View;

            Assert.That(driver.ReleaseHornCall(), Is.False, "시전 중이 아니면 아무 일도 하지 않는다");
            Assert.That(driver.UseSkill2(), Is.True);
            Assert.That(view.IsHornCallCasting, Is.True);
            Assert.That(view.IsHornCallActive, Is.False);
            Assert.That(view.IsHornCallOnSelf, Is.False);

            Assert.That(driver.ReleaseHornCall(), Is.True);
            Assert.That(view.IsHornCallCasting, Is.False);
            Assert.That(view.IsHornCallActive, Is.True);
            Assert.That(view.IsHornCallOnSelf, Is.True);
            Assert.That(driver.ReleaseHornCall(), Is.False);
        }

        private static FieldInfo DriverWallHitField()
        {
            return typeof(EmberKitDriver).GetField(nameof(EmberKitDriver.ChargeWallHit),
                BindingFlags.Instance | BindingFlags.NonPublic);
        }

        private static Delegate DriverWallHitHandler(EmberKitDriver driver)
        {
            return (Delegate)DriverWallHitField().GetValue(driver);
        }

        // 벽 판정(물리)을 거치지 않고 드라이버의 ChargeWallHit을 올린다.
        private static void RaiseDriverWallHit(EmberKitDriver driver, Unit unit, Vector3 point, Vector3 normal)
        {
            ((Action<Unit, Vector3, Vector3>)DriverWallHitHandler(driver)).Invoke(unit, point, normal);
        }
    }
}
