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
    /// <summary>트리 맨의 전구 장식 그랩과 별 장식(#355)을 실제 에셋과 프리팹으로 확인한다. 시간은 직접 흘린다.</summary>
    public class TreeManSkillTests : BossSkillTestBase
    {
        private readonly List<(Vector3 Displacement, float Duration)> pulls = new List<(Vector3, float)>();
        private readonly List<EnemyAttackKind> reports = new List<EnemyAttackKind>();

        [SetUp]
        public void ClearRecords()
        {
            pulls.Clear();
            reports.Clear();

            // 판의 기본 플레이어는 오브젝트가 없다. 무작위 대상에 섞이지 않게 멀리 둔다.
            matchRunner.Player.Position = new System.Numerics.Vector3(1000f, 0f, 0f);
        }

        [Test]
        public void Grab_AfterFiveSeconds_AimsThenHits_AndPullsInFrontOfBoss()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 15f));
            var boss = SummonBoss();
            Step(boss, 4.9f);
            Assert.That(Grab(boss).IsBusy, Is.False);
            Step(boss, 0.2f);
            Assert.That(Grab(boss).IsBusy, Is.True);

            StepGrab(boss, 0.75f);
            Assert.That(reports, Is.Not.Empty.And.All.EqualTo(EnemyAttackKind.GrabAim));
            StepGrab(boss, 0.7f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
            Assert.That(reports.Count(kind => kind == EnemyAttackKind.GrabThrow), Is.EqualTo(1));
            Assert.That(reports.Last(), Is.EqualTo(EnemyAttackKind.GrabEnd));
            Assert.That(pulls, Has.Count.EqualTo(1));
            Assert.That(Vector3.Distance(pulls[0].Displacement, new Vector3(0f, 0f, -13f)), Is.LessThan(0.01f));
            Assert.That(pulls[0].Duration, Is.EqualTo(13f / 25f).Within(0.001f));
        }

        [Test]
        public void Grab_PlayerSteppedAsideAfterThrow_Misses()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 15f));
            var boss = StartGrab();
            StepGrab(boss, 0.85f);
            Assert.That(reports.Last(), Is.EqualTo(EnemyAttackKind.GrabThrow));
            Move(player, new Vector3(3f, 0f, 15f));
            StepGrab(boss, 1f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(pulls, Is.Empty);
            Assert.That(Grab(boss).IsBusy, Is.False);
        }

        // 겨누는 동안에는 따라간다. 던지는 순간의 자리로 날아간다.
        [Test]
        public void Grab_FollowsTargetWhileAiming()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 15f));
            var boss = StartGrab();
            StepGrab(boss, 0.4f);
            Move(player, new Vector3(6f, 0f, 12f));
            StepGrab(boss, 1.2f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth - 30));
        }

        [Test]
        public void Grab_CatchesFirstPlayerOnTheWay()
        {
            var target = AddPlayer(new Vector3(0f, 0f, 18f));
            var boss = StartGrab();
            var other = AddPlayer(new Vector3(0f, 0f, 9f));
            StepGrab(boss, 2f);

            Assert.That(target.Unit.CurrentHealth, Is.EqualTo(target.Unit.MaxHealth));
            Assert.That(other.Unit.CurrentHealth, Is.EqualTo(other.Unit.MaxHealth - 30));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Grab_StoppedByWallOrCrate(bool crate)
        {
            var player = AddPlayer(new Vector3(0f, 0f, 15f));
            var boss = StartGrab();
            var wall = Wall(new Vector3(0f, 2f, 7f), new Vector3(4f, 4f, 0.5f));
            var box = new Destructible(100);
            if (crate)
            {
                wall.AddComponent<DestructibleLink>().Bind(box);
            }

            StepGrab(boss, 2f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(box.CurrentHealth, Is.EqualTo(crate ? 70 : 100));
            Assert.That(Grab(boss).IsBusy, Is.False);
        }

        // 굵은 판정이 상자를 넘어 바로 뒤의 플레이어에게 먼저 닿지 않는다.
        [Test]
        public void Grab_PlayerRightBehindThinCrate_IsCovered()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 10f));
            var boss = StartGrab();
            var box = new Destructible(100);
            Wall(new Vector3(0f, 1.5f, 9.5f), new Vector3(3f, 3f, 0.1f)).AddComponent<DestructibleLink>().Bind(box);
            StepGrab(boss, 2f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(box.CurrentHealth, Is.EqualTo(70));
        }

        [Test]
        public void Grab_WaitsUntilSomeoneVisibleIsInRange()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 25f));
            var boss = SummonBoss();
            Step(boss, 10f);
            Assert.That(Grab(boss).IsBusy, Is.False);

            var wall = Wall(new Vector3(0f, 2f, 7f), new Vector3(4f, 4f, 0.5f));
            Move(player, new Vector3(0f, 0f, 15f));
            Step(boss, 0.1f);
            Assert.That(Grab(boss).IsBusy, Is.False);

            Object.DestroyImmediate(wall);
            Step(boss, 0.1f);
            Assert.That(Grab(boss).IsBusy, Is.True);
        }

        [Test]
        public void Grab_BossDownedWhileAiming_Cancels()
        {
            var player = AddPlayer(new Vector3(0f, 0f, 15f));
            var boss = StartGrab();
            StepGrab(boss, 0.4f);
            Kill(boss.Unit);
            StepGrab(boss, 2f);

            Assert.That(player.Unit.CurrentHealth, Is.EqualTo(player.Unit.MaxHealth));
            Assert.That(reports.Last(), Is.EqualTo(EnemyAttackKind.GrabEnd));
        }

        [Test]
        public void Star_AfterFullCooldown_FollowsBossHead_AndUnbroken_DisguisesTenSeconds()
        {
            var boss = SummonBoss();
            Step(boss, 39.9f);
            Assert.That(AliveNamed("TreeStar"), Is.Empty);
            Step(boss, 0.2f);
            var star = AliveNamed("TreeStar").Single();
            Assert.That(star.Unit.MaxHealth, Is.EqualTo(900));

            boss.transform.position = new Vector3(5f, 0f, 2f);
            star.GetComponent<StarOrnament>().Step(9.9f);
            Assert.That(star.transform.position.x, Is.EqualTo(5f).Within(0.01f));
            Assert.That(star.transform.position.y, Is.GreaterThan(3.9f));
            var vision = StarVision.Of(context);
            Assert.That(vision.IsActive, Is.False);

            star.GetComponent<StarOrnament>().Step(0.2f);
            Assert.That(AliveNamed("TreeStar"), Is.Empty);
            Assert.That(vision.TypeId, Is.EqualTo("tree-star"));
            vision.Step(9.9f);
            Assert.That(vision.IsActive, Is.True);
            vision.Step(0.2f);
            Assert.That(vision.IsActive, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Star_BrokenOrBossDowned_DisguisesNobody(bool breakStar)
        {
            var boss = SummonBoss();
            Step(boss, 40.1f);
            var star = AliveNamed("TreeStar").Single();
            Kill(breakStar ? star.Unit : boss.Unit);
            star.GetComponent<StarOrnament>().Step(0.1f);
            star.GetComponent<StarOrnament>().Step(20f);

            Assert.That(AliveNamed("TreeStar"), Is.Empty);
            Assert.That(StarVision.Of(context).IsActive, Is.False);
        }

        // 사격은 콜라이더를 레이로 찾는다.
        [Test]
        public void Star_IsHitByRay_AndStaysUnderLowCeiling()
        {
            Wall(new Vector3(0f, 4.6f, 0f), new Vector3(20f, 0.2f, 20f));
            Step(SummonBoss(), 40.1f);
            var star = AliveNamed("TreeStar").Single();
            Physics.SyncTransforms();
            Assert.That(star.transform.position.y + 0.6f, Is.LessThan(4.5f));

            var at = star.transform.position;
            Assert.That(Physics.Raycast(at + Vector3.forward * 10f, Vector3.back, out var hit, 20f), Is.True);
            Assert.That(UnitLink.TryGetDamageable(hit.collider, out var target) && ReferenceEquals(target, star.Unit), Is.True);
        }

        [Test]
        public void Disguise_EndsOnRestart()
        {
            var vision = StarVision.Of(context);
            vision.Begin("tree-star", null, 10f);
            matchRunner.Restart();
            vision.Step(0.1f);

            Assert.That(vision.IsActive, Is.False);
        }

        [Test]
        public void MatchPlan_FindsStar_WithDisguise()
        {
            var plan = AssetDatabase.LoadAssetAtPath<MatchPlanAsset>("Assets/Game/Data/Waves/MatchPlanPlaceholder.asset");

            Assert.That(plan.TryFindEnemy("tree-star", out var star), Is.True);
            var shape = star.Prefab.GetComponent<StarOrnament>().DisguisePrefab;
            Assert.That(shape, Is.Not.Null);
            Assert.That(shape.GetComponentInChildren<Collider>(), Is.Null);
        }

        private UnitLink SummonBoss()
        {
            var boss = Summon("TreeManType", 0f);
            boss.GetComponent<EnemyAttackFeedback>().Reported += (_, view) => reports.Add(view.Kind);
            return boss;
        }

        private UnitLink StartGrab()
        {
            var boss = SummonBoss();
            Step(boss, 5.1f);
            Assert.That(Grab(boss).IsBusy, Is.True);
            return boss;
        }

        private static BulbGrab Grab(UnitLink boss)
        {
            return boss.GetComponent<BulbGrab>();
        }

        private static void StepGrab(UnitLink boss, float seconds)
        {
            for (var left = seconds; left > 0f; left -= 0.05f)
            {
                Grab(boss).Step(0.05f);
            }
        }

        // 다른 PC가 옮기는 플레이어. 끌기는 그 PC에 넘기는 값(KnockedBack)으로 본다.
        private UnitLink AddPlayer(Vector3 position)
        {
            var body = NewObject("Player");
            body.transform.position = position;
            var controller = body.AddComponent<CharacterController>();
            controller.center = Vector3.up * 0.9f;
            controller.height = 1.8f;
            controller.radius = 0.35f;
            var motor = body.AddComponent<UnitMotorDriver>();
            motor.MovedRemotely = true;
            motor.KnockedBack += (displacement, duration) => pulls.Add((displacement, duration));
            var link = body.AddComponent<UnitLink>();
            link.Bind(context.Registry.Create(new UnitDefinition(250, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Player, position.ToNumerics()));
            // 에디트 모드에서는 바꾼 몸 크기가 물리에 바로 들어가지 않는다.
            controller.enabled = false;
            controller.enabled = true;
            Physics.SyncTransforms();
            return link;
        }

        private static void Move(UnitLink link, Vector3 position)
        {
            link.transform.position = position;
            Physics.SyncTransforms();
        }
    }
}
