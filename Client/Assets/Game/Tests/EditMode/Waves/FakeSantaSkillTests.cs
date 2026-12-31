using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Waves.Tests
{
    /// <summary>가짜 산타의 썰매 소환과 루돌프 머신건(#356)을 실제 에셋과 프리팹으로 확인한다. 시간은 직접 흘린다.</summary>
    public class FakeSantaSkillTests : BossSkillTestBase
    {
        private readonly List<EnemyAttackView> reports = new List<EnemyAttackView>();

        [SetUp]
        public void ClearRecords()
        {
            reports.Clear();
            MoveDefaultPlayerAway();
        }

        [Test]
        public void Sled_WarnsOneSecond_ThenDragsToTheEnd_WithoutCrash()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 12f));
            var boss = SummonBoss();
            Step(boss, 4.9f);
            Assert.That(Sled(boss).IsBusy, Is.False);
            Step(boss, 0.2f);
            Assert.That(Sled(boss).IsBusy, Is.True);

            StepSled(boss, 0.95f);
            Assert.That(reports.Single().Kind, Is.EqualTo(EnemyAttackKind.SledWarn));
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));

            StepSled(boss, 0.8f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(player.Unit.IsStunned, Is.True);

            StepSled(boss, 1f);
            Assert.That(Sled(boss).IsBusy, Is.False);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(player.Unit.StunRemaining, Is.LessThan(1f));
            Assert.That(reports.Last().To.z, Is.EqualTo(24f).Within(0.05f));
            // 닿은 자리(약 11m)부터 길 끝(24m)까지 앞으로만 끌린다.
            var total = pulls.Aggregate(Vector3.zero, (sum, pull) => sum + pull.Displacement);
            Assert.That(total.z, Is.InRange(12.5f, 14f));
            Assert.That(Mathf.Abs(total.x), Is.LessThan(0.01f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Sled_DraggedIntoWallOrCrate_CrashesAndStuns(bool crate)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 8f));
            var wall = Wall(new Vector3(0f, 2f, 16f), new Vector3(6f, 4f, 0.5f));
            var box = new Destructible(100);
            if (crate)
            {
                wall.AddComponent<DestructibleLink>().Bind(box);
            }

            StepSled(StartSled(), 3f, player);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 100));
            Assert.That(player.Unit.StunRemaining, Is.EqualTo(2f));
            Assert.That(box.IsBroken, Is.EqualTo(crate));
            Assert.That(reports.Last().To.z, Is.InRange(14.5f, 15.6f));
            // 닿은 자리(약 7m)에서 썰매가 멈춘 자리까지만 민다. 부서진 상자 너머로 더 밀지 않는다.
            Assert.That(pulls.Sum(pull => pull.Displacement.z), Is.InRange(7f, 8.7f));
        }

        // 다른 PC가 옮기는 플레이어는 서버에서 늦게 따라온다. 그래도 곁까지 오면 맞는다.
        // 기다리는 동안 보스가 쓰러져도 이미 부딪힌 결과는 받는다.
        [Test]
        public void Sled_PlayerArrivesLate_StillCrashes([Values] bool bossDowned)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 8f));
            Wall(new Vector3(0f, 2f, 16f), new Vector3(6f, 4f, 0.5f));
            var boss = StartSled();
            for (var step = 0; step < 100 && reports.Last().Kind != EnemyAttackKind.SledEnd; step++)
            {
                StepSled(boss, 0.05f);
            }

            StepSled(boss, 0.3f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(player.Unit.IsStunned, Is.True);
            if (bossDowned)
            {
                Kill(boss.Unit);
            }

            Move(player, new Vector3(0f, 0f, 15.4f));
            StepSled(boss, 0.05f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 100));
            Assert.That(player.Unit.StunRemaining, Is.EqualTo(2f));
        }

        // 끌려가다 무언가에 걸려 뒤에 남았다.
        [Test]
        public void Sled_PlayerLeftBehind_IsNotHurtByCrash([Values] bool remote)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 8f));
            player.GetComponent<UnitMotorDriver>().MovedRemotely = remote;
            Wall(new Vector3(0f, 2f, 16f), new Vector3(6f, 4f, 0.5f));
            var boss = StartSled();
            StepSled(boss, 3f);

            Assert.That(reports.Last().Kind, Is.EqualTo(EnemyAttackKind.SledEnd));
            Assert.That(reports.Last().To.z, Is.InRange(14.5f, 15.6f));
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(player.Unit.StunRemaining, Is.LessThan(2f));
            Assert.That(Sled(boss).IsBusy, Is.False);

            // 기다리는 시간이 지난 뒤에 오면 맞지 않는다.
            Move(player, new Vector3(0f, 0f, 15.4f));
            StepSled(boss, 0.5f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
        }

        [Test]
        public void Boss_StunnedOrHeld_StartsNothing_AndUsesSkillsAfterwards([Values] bool stunned)
        {
            AddPlayer(new Vector3(0f, 0f, 12f));
            var boss = SummonBoss();
            var release = Disable(boss.Unit, stunned);
            Step(boss, 46f);
            Assert.That(Sled(boss).IsBusy, Is.False);
            Assert.That(AliveNamed("RudolphTurret"), Is.Empty);

            release();
            Step(boss, 0.1f);
            Step(boss, 0.1f);
            Assert.That(Sled(boss).IsBusy, Is.True);
            Assert.That(AliveNamed("RudolphTurret"), Has.Count.EqualTo(1));
        }

        // 알리는 동안이면 나오지 않고, 이미 달리면 그대로 간다.
        [Test]
        public void Sled_BossStunnedOrHeld_StopsOnlyWhileWarning([Values] bool stunned, [Values] bool running)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 18f));
            var boss = StartSled();
            StepSled(boss, running ? 1.4f : 0.5f);
            Disable(boss.Unit, stunned);
            StepSled(boss, 0.05f);
            Assert.That(Sled(boss).IsBusy, Is.EqualTo(running));
            StepSled(boss, 3f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - (running ? 30 : 0)));
            Assert.That(reports.Last().Kind, Is.EqualTo(EnemyAttackKind.SledEnd));
        }

        [Test]
        public void Sled_CrateBeforePlayer_ProtectsPlayer()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 12f));
            var box = new Destructible(100);
            Wall(new Vector3(0f, 1f, 11.4f), new Vector3(2f, 2f, 0.2f)).AddComponent<DestructibleLink>().Bind(box);
            StepSled(StartSled(), 3f);

            Assert.That(box.IsBroken, Is.True);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
        }

        // 방향은 알리기 시작할 때 정한다. 1초 안에 비키면 맞지 않는다.
        [Test]
        public void Sled_PlayerLeftThePath_IsNotHit()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 12f));
            var boss = StartSled();
            StepSled(boss, 0.5f);
            Move(player, new Vector3(2f, 0f, 12f));
            StepSled(boss, 3f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(pulls, Is.Empty);
        }

        [Test]
        public void Sled_OnlyFirstPlayer_AndPassesEnemies()
        {
            var first = AddPlayer(new Vector3(0f, 0f, 10f));
            var second = AddPlayer(new Vector3(0f, 0f, 14f));
            var enemy = Summon("PotbellyType", 0f);
            Move(enemy, new Vector3(0f, 0f, 5f));
            StepSled(StartSled(), 3f);

            Assert.That(first.Unit.CurrentHealth, Is.EqualTo(first.Unit.MaxHealth - 30));
            Assert.That(second.Unit.CurrentHealth, Is.EqualTo(second.Unit.MaxHealth));
            Assert.That(enemy.Unit.CurrentHealth, Is.EqualTo(enemy.Unit.MaxHealth));
        }

        [TestCase(0.5f)]
        [TestCase(1.4f)]
        public void Sled_BossDowned_Cancels(float after)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 18f));
            var boss = StartSled();
            StepSled(boss, after);
            Kill(boss.Unit);
            StepSled(boss, 3f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(reports.Last().Kind, Is.EqualTo(EnemyAttackKind.SledEnd));
        }

        [Test]
        public void Sled_BossDownedWhileDragging_ReleasesWithoutCrash()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 8f));
            Wall(new Vector3(0f, 2f, 16f), new Vector3(6f, 4f, 0.5f));
            var boss = StartSled();
            StepSled(boss, 1.6f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Kill(boss.Unit);
            var count = pulls.Count;
            StepSled(boss, 3f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(pulls, Has.Count.EqualTo(count));
        }

        // 1m 이하로 낮아지는 턱은 벽으로 보지 않고 내려간다.
        [Test]
        public void SledPath_GoesDownLowLedge([Values(0.3f, 0.7f, 0.95f)] float drop, [Values(5f, 5.1f, 5.4f)] float edge)
        {
            Wall(new Vector3(0f, drop * 0.5f, 0f), new Vector3(6f, drop, edge * 2f));
            var path = new SledPath();

            path.Build(Vector3.up * drop, Vector3.forward, 14f);

            Assert.That(path.EndsAtWall, Is.False);
            Assert.That(path.Length, Is.EqualTo(14f).Within(0.01f));
            Assert.That(path.PointAt(13f).y, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void SledPath_FollowsRamp_StopsAtHighStep_AndAtEdge()
        {
            var ramp = NewObject("Ramp");
            ramp.AddComponent<BoxCollider>().size = new Vector3(6f, 1f, 12f);
            ramp.transform.SetPositionAndRotation(new Vector3(0f, 1f, 10f), Quaternion.Euler(-25f, 0f, 0f));
            var step = Wall(new Vector3(50f, 0.5f, 10f), new Vector3(6f, 1f, 6f));
            var tower = Wall(new Vector3(100f, 5f, 0f), new Vector3(6f, 10f, 20f));
            Physics.SyncTransforms();
            var path = new SledPath();

            path.Build(Vector3.zero, Vector3.forward, 14f);
            Assert.That(path.EndsAtWall, Is.False);
            Assert.That(path.PointAt(12f).y, Is.GreaterThan(1.5f));

            path.Build(new Vector3(step.transform.position.x, 0f, 0f), Vector3.forward, 24f);
            Assert.That(path.EndsAtWall, Is.True);
            Assert.That(path.Length, Is.InRange(5.5f, 7f));

            path.Build(new Vector3(tower.transform.position.x, 10f, 0f), Vector3.forward, 24f);
            Assert.That(path.EndsAtWall, Is.False);
            Assert.That(path.Length, Is.InRange(9f, 10.1f));
        }

        [Test]
        public void Turret_AfterFullCooldown_ShootsVisiblePlayer_AndLeavesAfterEightSeconds()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 20f));
            var boss = SummonBoss();
            Step(boss, 44.9f);
            Assert.That(AliveNamed("RudolphTurret"), Is.Empty);
            Step(boss, 0.2f);
            var turret = AliveNamed("RudolphTurret").Single();
            Physics.SyncTransforms();
            Assert.That(turret.Unit.MaxHealth, Is.EqualTo(500));

            // 초당 8발, 한 발 6.
            StepTurret(turret, 1f);
            Assert.That(player.Unit.MaxHealth - player.Unit.CurrentHealth, Is.InRange(42, 54));
            Assert.That((turret.transform.position - boss.transform.position).magnitude, Is.LessThan(4f));

            var wall = Wall(new Vector3(0f, 2f, 15f), new Vector3(40f, 4f, 0.5f));
            var health = player.Unit.CurrentHealth;
            StepTurret(turret, 1f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(health));

            var box = new Destructible(1000);
            wall.AddComponent<DestructibleLink>().Bind(box);
            StepTurret(turret, 1f);
            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(health));
            Assert.That(1000 - box.CurrentHealth, Is.InRange(42, 54));

            turret.GetComponent<UnitLifetime>().Step(7.9f);
            Assert.That(AliveNamed("RudolphTurret"), Has.Count.EqualTo(1));
            turret.GetComponent<UnitLifetime>().Step(0.2f);
            Assert.That(AliveNamed("RudolphTurret"), Is.Empty);
        }

        [Test]
        public void MatchPlan_FindsTurret_AndFinalBossStillWinsOnDefeat()
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>("Assets/Game/Data/Waves/MatchPlanPlaceholder.asset");

            Assert.That(plan.TryFindEnemy("rudolph-turret", out var turret), Is.True);
            Assert.That(turret.WinsMatchOnDefeat, Is.False);
            Assert.That(Load("FakeSantaType").WinsMatchOnDefeat, Is.True);
        }

        private UnitLink SummonBoss()
        {
            var boss = Summon("FakeSantaType", 0f);
            boss.GetComponent<EnemyAttackFeedback>().Reported += (_, view) => reports.Add(view);
            return boss;
        }

        private UnitLink StartSled()
        {
            var boss = SummonBoss();
            Step(boss, 5.1f);
            Assert.That(Sled(boss).IsBusy, Is.True);
            return boss;
        }

        private static SantaSled Sled(UnitLink boss)
        {
            return boss.GetComponent<SantaSled>();
        }

        // follower가 있으면 밀린 만큼 앞으로 옮긴다. 벽 앞(z 15.4)에서 멈춘다.
        private void StepSled(UnitLink boss, float seconds, UnitLink follower = null)
        {
            var start = follower != null ? follower.transform.position.z : 0f;
            for (var left = seconds; left > 1e-4f; left -= 0.05f)
            {
                Sled(boss).Step(0.05f);
                if (follower != null)
                {
                    Move(follower, new Vector3(0f, 0f, Mathf.Min(15.4f, start + pulls.Sum(pull => pull.Displacement.z))));
                }
            }
        }

        private static void StepTurret(UnitLink turret, float seconds)
        {
            for (var left = seconds; left > 1e-4f; left -= 0.05f)
            {
                turret.GetComponent<RangedHarasserDriver>().Step(0.05f);
            }
        }
    }
}
