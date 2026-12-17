using System.Collections;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 엠버의 뿔 들이받기(스킬 1)를 실제 프리팹으로 확인한다. 돌진 거리는 에셋 값(지금 20m/s × 0.4초 = 8m)에서 읽는다.
    /// 끌고 가기·벽 막힘·끝 밀림(#127, #159)과 낮은 프레임의 계단 오르기(#104)는 시험 씬에서 손으로 확인하던 것이다.
    /// 스킬 키(Shift)는 커서가 잠겨 있어야 받는데(PlayerSkillInput) batchmode에서는 커서가 잠기지 않아, 키 대신
    /// PlayerSkillInput이 부르는 것과 같은 EmberKitDriver.UseSkill1을 몸의 정면(시점이 수평이라 카메라 정면과 같다)으로 부른다.
    /// </summary>
    public class ChargePlayTests : PlayTestFixture
    {
        // 엠버 컨트롤러 반지름(프리팹 0.35, 기획서 이동 캡슐 지름 70cm, #235)과 시험용 적 반지름(TestStage.Enemy 0.4).
        private const float Radius = 0.35f;
        private const float EnemyRadius = 0.4f;

        private void UseCharge()
        {
            var used = Ember.GetComponent<EmberKitDriver>().UseSkill1(Ember.transform.forward);
            Assert.That(used && Ember.Kit.IsCharging, Is.True, "뿔 들이받기를 쓴다");
        }

        // ---- #127 벽에 정면으로 막히면 그 자리에서 돌진이 끝난다 ----

        [UnityTest]
        public IEnumerator Charge_IntoWall_StopsAtWall()
        {
            const float wallZ = 4f;
            TestStage.Floor();
            TestStage.Block("Wall", -5f, 5f, wallZ, wallZ + 0.5f, 3f);
            yield return SpawnEmber(Vector3.zero);
            var driver = Ember.GetComponent<EmberKitDriver>();
            var wallHits = 0;
            driver.ChargeWallHit += (unit, point, normal) => wallHits++;

            UseCharge();
            var chargeFrames = 1;
            for (var i = 0; i < FramesFor(1f) && Ember.Kit.IsCharging; i++)
            {
                yield return null;
                chargeFrames++;
            }

            yield return WaitSeconds(0.3f);

            var end = Ember.transform.position;
            var duration = Ember.Kit.Definition.Charge.Duration;
            var chargeTime = chargeFrames * Time.captureDeltaTime;
            var info = "end=" + end.ToString("F3") + " chargeTime=" + chargeTime.ToString("F3") + " wallHits=" + wallHits;
            TestContext.WriteLine(info);
            Assert.That(Ember.Kit.IsCharging, Is.False, info);
            Assert.That(chargeTime, Is.LessThan(duration * 0.75f), "벽에 닿아 지속 시간보다 일찍 끝났다. " + info);
            Assert.That(end.z, Is.LessThan(wallZ - Radius + 0.02f), "벽을 뚫지 않았다. " + info);
            Assert.That(end.z, Is.GreaterThan(wallZ - Radius - 0.2f), "벽 앞까지 갔다. " + info);
            Assert.That(wallHits, Is.EqualTo(1), "벽에 부딪힌 자리를 한 번 알린다(#170). " + info);
        }

        // ---- #127 닿은 적을 끝까지 끌고 가고, 끝나면 띄워서 민다. #159 민 적은 착지한 뒤 다시 움직인다 ----

        [UnityTest]
        public IEnumerator Charge_CarriesEnemy_PushesIt_EnemyMovesAgainAfterLanding()
        {
            const float enemyStartZ = 2.5f;
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var enemy = TestStage.Enemy(Runner, new Vector3(0f, 0f, enemyStartZ));
            var enemyMotor = enemy.GetComponent<UnitMotorDriver>();
            yield return Settle(enemy.transform, enemyMotor);

            UseCharge();
            var wasHeld = false;
            var minGapWhileHeld = float.PositiveInfinity;
            for (var i = 0; i < FramesFor(1f) && Ember.Kit.IsCharging; i++)
            {
                yield return null;
                if (enemy.Unit.IsHeld)
                {
                    wasHeld = true;
                    minGapWhileHeld = Mathf.Min(minGapWhileHeld, enemy.transform.position.z - Ember.transform.position.z);
                }
            }

            var emberEnd = Ember.transform.position;
            var enemyAtChargeEnd = enemy.transform.position;
            yield return WaitUntil(() => !enemyMotor.IsLaunched && enemyMotor.IsGrounded, 1.5f, "민 적이 착지한다");
            var enemyLanded = enemy.transform.position;

            var info = "emberEnd=" + emberEnd.ToString("F3") + " enemyAtChargeEnd=" + enemyAtChargeEnd.ToString("F3") +
                       " enemyLanded=" + enemyLanded.ToString("F3") + " minGapWhileHeld=" + minGapWhileHeld.ToString("F3") +
                       " health=" + enemy.Unit.CurrentHealth;
            TestContext.WriteLine(info);
            var chargeDistance = Ember.Kit.Definition.ChargeSpeed * Ember.Kit.Definition.Charge.Duration;
            Assert.That(wasHeld, Is.True, "닿은 적이 붙잡혀 끌려갔다. " + info);
            Assert.That(minGapWhileHeld, Is.GreaterThan(Radius + EnemyRadius - 0.05f), "끌려가는 동안 엠버 앞에 몸이 겹치지 않게 붙어 있다. " + info);
            Assert.That(emberEnd.z, Is.GreaterThan(chargeDistance - 0.5f), "적을 끌고도 돌진 거리를 거의 다 갔다. " + info);
            Assert.That(enemyAtChargeEnd.z - emberEnd.z, Is.LessThan(Radius + EnemyRadius + 0.5f), "돌진이 끝날 때 적은 엠버 바로 앞이다. " + info);
            Assert.That(enemyLanded.z - enemyAtChargeEnd.z, Is.GreaterThan(0.5f), "끝에서 앞으로 밀렸다. " + info);
            Assert.That(enemy.Unit.CurrentHealth, Is.LessThan(enemy.Unit.MaxHealth), "닿은 피해를 받았다. " + info);
            Assert.That(enemy.Unit.IsHeld, Is.False, info);
            Assert.That(enemy.Unit.IsStunned, Is.False, "막히지 않았으니 기절하지 않는다. " + info);

            // 착지한 뒤 이동 의도를 넣으면 다시 걷는다(띄움이 끝나 남은 상태가 이동을 막지 않는다).
            enemyMotor.SetIntent(new MoveIntent(new System.Numerics.Vector3(1f, 0f, 0f), false));
            yield return WaitSeconds(0.5f);
            var walked = TestStage.Flat(enemy.transform.position - enemyLanded);
            TestContext.WriteLine("walked after landing=" + walked.ToString("F3"));
            Assert.That(walked, Is.GreaterThan(1.5f), "착지한 뒤 다시 걷는다. walked=" + walked.ToString("F3"));
        }

        // ---- #104 낮은 프레임(30fps)에서도 돌진이 계단을 끝까지 오른다 ----

        // 30fps에서 돌진은 한 프레임에 0.67m를 가 계단 여러 칸을 한 번에 넘는다. 나눠 옮기기(#104) 전에는 첫 칸들에 막혀 멈춰 섰다.
        // #104의 완료 조건: 30fps에서 돌진으로 계단(0.20×0.35m, 0.15×0.30m)을 끝까지 오른다.
        [UnityTest]
        public IEnumerator Charge_UpStairsAt30Fps_ClimbsFullDistance([Values(0.2f, 0.15f)] float rise)
        {
            var run = rise > 0.175f ? 0.35f : 0.3f;
            yield return ChargeUpStairs(30f, rise, run);
        }

        // 조건(30fps)보다 낮은 15fps(한 프레임 1.33m)에서는 계단을 오르기는 하지만 돌진이 한 프레임 일찍 끝나 6.67m만 간다(평지 15fps는 8m).
        // 그 프레임에 벽 부딪힘 알림(ChargeWallHit)이 한 번 올라, 몇 칸 앞의 계단 앞면을 정면 벽으로 본 것(ChargeSweep)으로 보인다.
        // 30·20fps에서는 8m를 다 간다. 15fps를 지켜야 할지 정해지면 Ignore를 뗀다.
        [UnityTest]
        [Ignore("#175에서 발견: 15fps 돌진이 계단에서 6.67m에 끝남(기대 8m, 벽으로 판정되어 끝남). 지킬지 정할 티켓 필요")]
        public IEnumerator Charge_UpStairsAt15Fps_ClimbsFullDistance()
        {
            yield return ChargeUpStairs(15f, 0.2f, 0.35f);
        }

        private IEnumerator ChargeUpStairs(float fps, float rise, float run)
        {
            const float frontZ = 1.5f;
            SetFrameRate(fps);
            TestStage.Floor();
            TestStage.Stairs(frontZ, rise, run, Mathf.CeilToInt(8f / run) + 1, topLength: 5f);
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;
            var wallHits = 0;
            Ember.GetComponent<EmberKitDriver>().ChargeWallHit += (unit, point, normal) => wallHits++;

            UseCharge();
            yield return WaitUntil(() => !Ember.Kit.IsCharging, 1f, "돌진이 끝난다");
            yield return WaitSeconds(0.5f);

            var end = Ember.transform.position;
            var chargeDistance = Ember.Kit.Definition.ChargeSpeed * Ember.Kit.Definition.Charge.Duration;

            // 계단 위에 서 있다. 캡슐 아래 반구가 앞 칸 모서리에 걸쳐 설 수 있어 발밑 칸부터 캡슐 앞끝 아래 칸 높이까지를 본다
            // (EditMode UnitMotorSubstepTests와 같은 판정).
            var under = (Mathf.FloorToInt((end.z - frontZ) / run) + 1) * rise + restY;
            var front = (Mathf.FloorToInt((end.z + Radius - frontZ) / run) + 1) * rise + restY;
            var info = fps + "fps " + rise + "x" + run + ": end=" + end.ToString("F3") + " chargeDistance=" + chargeDistance +
                       " stepY=" + under.ToString("F3") + ".." + front.ToString("F3") + " wallHits=" + wallHits;
            TestContext.WriteLine(info);
            Assert.That(end.z, Is.GreaterThan(chargeDistance - 0.1f), "돌진 거리를 다 갔다(계단에 막히지 않았다). " + info);
            Assert.That(end.y, Is.InRange(under - 0.05f, front + 0.1f), "계단 위에 섰다. " + info);
            Assert.That(EmberMotor.IsGrounded, Is.True, info);
            Assert.That(wallHits, Is.EqualTo(0), "계단을 벽으로 보지 않았다. " + info);
        }
    }
}
