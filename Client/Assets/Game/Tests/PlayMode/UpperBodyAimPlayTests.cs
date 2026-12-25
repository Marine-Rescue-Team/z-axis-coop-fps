using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.PlayMode.Tests
{
    /// <summary>엠버 3인칭 몸의 총구가 보는 방향을 향하는지(#300) 실제 프리팹과 애니메이터로 확인한다.</summary>
    public class UpperBodyAimPlayTests : PlayTestFixture
    {
        // 모든 LateUpdate가 끝난 뒤의 자세를 잰다(화면에 나오는 자세).
        [DefaultExecutionOrder(2000)]
        private sealed class AfterPose : MonoBehaviour
        {
            public Action Measure;

            private void LateUpdate()
            {
                Measure?.Invoke();
            }
        }

        private sealed class Body
        {
            public readonly Transform Root;
            public readonly Transform Muzzle;
            public float GunYaw;
            public float GunPitch;

            public Body(Component ember)
            {
                var animator = ember.GetComponent<CharacterAnimationDriver>().Animator;
                // 배치 모드에서는 몸이 화면에 나오지 않아 기본 컬링이면 뼈를 쓰지 않는다.
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Root = animator.transform;
                Muzzle = Root.GetComponentsInChildren<Transform>(true).First(part => part.name == "Muzzle");
                new GameObject("AfterPose").AddComponent<AfterPose>().Measure = Measure;
            }

            private void Measure()
            {
                var forward = Root.InverseTransformDirection(Muzzle.forward);
                GunYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                GunPitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
        }

        private static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("그래픽이 없으면 상체를 보정하지 않는다.");
            }
        }

        private IEnumerator Fire(float seconds, Action eachFrame = null)
        {
            var attack = Ember.GetComponent<PlayerWeapon>().Attack;
            for (var i = 0; i < FramesFor(seconds); i++)
            {
                attack.TryFire();
                yield return null;
                eachFrame?.Invoke();
            }
        }

        [UnityTest]
        public IEnumerator FiringWhileStrafing_PointsTheGunForward_AndWalkingIsUnchanged()
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var body = new Body(Ember);
            foreach (var keys in new[] { new[] { Key.A }, new[] { Key.D }, new[] { Key.A, Key.LeftCtrl } })
            {
                ReleaseAllKeys();
                HoldKeys(keys);
                yield return WaitSeconds(0.6f);
                var name = string.Join("+", keys);
                // 걷기만 할 때는 보정이 없는 것과 같다(보는 각도 0).
                var walk = body.GunYaw;
                Ember.GetComponent<UpperBodyAim>().enabled = false;
                yield return null;
                yield return null;
                Assert.That(body.GunYaw, Is.EqualTo(walk).Within(4f), name + " 걷기");
                Ember.GetComponent<UpperBodyAim>().enabled = true;

                yield return Fire(0.3f);
                yield return Fire(0.5f, () => Assert.That(body.GunYaw, Is.EqualTo(0f).Within(3f), name + " 쏘기"));
                yield return WaitSeconds(0.6f);
            }
        }

        // 호령 동작의 가슴은 제자리에서 서 있을 때와 10도쯤 다르다. 골반을 따라 돌면 80도 넘게 벗어난다.
        [UnityTest]
        public IEnumerator HornCallWhileStrafing_KeepsTheChestForward([Values(Key.A, Key.D)] Key key)
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var body = new Body(Ember);
            var chest = body.Root.GetComponentsInChildren<Transform>(true).First(part => part.name == "CC_Base_Spine02");
            var head = body.Root.GetComponentsInChildren<Transform>(true).First(part => part.name == "CC_Base_Head");
            yield return WaitSeconds(0.4f);
            var standing = Quaternion.Inverse(body.Root.rotation) * chest.rotation;
            var standingHead = Quaternion.Inverse(body.Root.rotation) * head.rotation;
            float Yaw(Transform part, Quaternion from)
            {
                var turned = Quaternion.Inverse(body.Root.rotation) * part.rotation * Quaternion.Inverse(from) * Vector3.forward;
                return Mathf.Atan2(turned.x, turned.z) * Mathf.Rad2Deg;
            }

            HoldKeys(key);
            yield return WaitSeconds(0.6f);
            Assert.That(Ember.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
            yield return WaitSeconds(0.2f);
            for (var i = 0; i < FramesFor(0.6f); i++)
            {
                yield return null;
                Assert.That(Yaw(chest, standing), Is.EqualTo(0f).Within(25f));
                Assert.That(Yaw(head, standingHead), Is.EqualTo(0f).Within(12f));
            }
        }

        // 옆으로 걷는(쏘는) 자세에서 애니메이터가 뼈를 다시 쓰지 않는 동안(화면 밖, 시간 멈춤) 어느 뼈도 더 돌거나 옮겨 가지 않는다.
        [UnityTest]
        public IEnumerator Strafing_DoesNotTurnFurther_WhilePausedOrUnseen([Values] bool paused, [Values] bool firing)
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var body = new Body(Ember);
            HoldKeys(Key.A);
            yield return WaitSeconds(0.6f);
            if (firing)
            {
                yield return Fire(0.4f);
            }

            if (paused)
            {
                Time.timeScale = 0f;
            }
            else
            {
                body.Root.GetComponent<Animator>().cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }

            yield return null;
            var bones = BodyBones();
            var before = bones.Select(bone => (bone.localPosition, bone.localRotation)).ToArray();
            for (var i = 0; i < 20; i++)
            {
                yield return null;
                AssertStill(bones, before, i + "프레임 뒤");
            }
        }

        private Transform[] BodyBones() => Ember.GetComponent<CharacterAnimationDriver>().Animator.GetComponentsInChildren<Transform>(true)
            .Where(part => part.name.StartsWith("CC_Base_")).ToArray();

        private static void AssertStill(Transform[] bones, (Vector3, Quaternion)[] before, string when)
        {
            for (var b = 0; b < bones.Length; b++)
            {
                Assert.That((bones[b].localPosition - before[b].Item1).magnitude, Is.LessThan(1e-4f), bones[b].name + " 자리, " + when);
                Assert.That(Quaternion.Angle(bones[b].localRotation, before[b].Item2), Is.LessThan(0.1f), bones[b].name + " 회전, " + when);
            }
        }

        public enum Doing
        {
            Walking,
            Firing,
            HornCall,
        }

        // 옆으로 걷다 쓰러지면 보이던 자세에서 튀지 않고 무너져 눕는다. 되살아나 서면 골반과 다리가 옮겨진 채 남지 않는다(화면 밖에서도, 되풀이해도).
        [UnityTest]
        public IEnumerator DownedWhileStrafing_LiesDown_AndStandsUpAsBefore([Values] Doing doing, [Values(Key.A, Key.D)] Key key, [Values] bool crouched)
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero, runnerJson: "{\"playerReviveDelay\":60}");
            var animator = Ember.GetComponent<CharacterAnimationDriver>().Animator;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            yield return WaitSeconds(0.6f);
            var bones = BodyBones();
            var standing = bones.Select(bone => (bone.localPosition, bone.localRotation)).ToArray();
            var ragdoll = Ember.GetComponent<CharacterRagdoll>();
            var hip = ragdoll.Bodies[0].transform;
            var unit = Ember.PlayerUnit;
            for (var round = 0; round < 2; round++)
            {
                HoldKeys(key);
                if (crouched)
                {
                    HoldKeys(Key.LeftCtrl);
                }

                yield return WaitSeconds(0.7f);
                if (doing == Doing.Firing)
                {
                    yield return Fire(0.3f);
                }
                else if (doing == Doing.HornCall && round == 0)
                {
                    // 두 번째는 재사용 대기 중이라 걷기만 한다.
                    Assert.That(Ember.GetComponent<EmberKitDriver>().UseSkill2(), Is.True);
                    yield return WaitSeconds(0.4f);
                }

                var start = hip.position;
                unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
                Assert.That(ragdoll.IsActive, Is.True);
                Assert.That((hip.position - start).magnitude, Is.LessThan(0.01f), "쓰러지는 순간 튀지 않는다");
                ReleaseAllKeys();
                yield return WaitUntil(() => ragdoll.IsResting, 7f, "몸이 멈춘다");
                Assert.That(hip.position.y, Is.LessThan(0.6f), "눕는다");

                // 화면 밖에서 되살아나면 애니메이터가 뼈를 다시 쓰지 않는다. 그동안에도 골반은 한 번 옮긴 거리보다 멀리 가지 않는다.
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                unit.Revive(unit.Position, unit.MaxHealth);
                for (var i = 0; i < FramesFor(0.4f); i++)
                {
                    yield return null;
                    Assert.That((hip.localPosition - standing[System.Array.IndexOf(bones, hip)].Item1).magnitude, Is.LessThan(0.35f), "부활한 뒤 " + i + "프레임");
                }

                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                yield return WaitUntil(() => !unit.IsInvincible, 10f, "부활 직후 무적이 끝난다");
                yield return WaitSeconds(0.6f);
                for (var b = 0; b < bones.Length; b++)
                {
                    // 서 있는 동작이 스스로 흔들리는 만큼(무릎이 10도쯤)은 다르다.
                    Assert.That((bones[b].localPosition - standing[b].Item1).magnitude, Is.LessThan(0.03f), bones[b].name + " 자리");
                    Assert.That(Quaternion.Angle(bones[b].localRotation, standing[b].Item2), Is.LessThan(15f), bones[b].name + " 회전");
                }
            }
        }

        // 벽에 비껴 미끄러지면 몸에 대해 옆과 뒤쪽 대각선 사이(약 112도)로 계속 움직인다(#302). 다른 PC에서 보이는 엠버도 같아야 한다.
        [UnityTest]
        public IEnumerator SlidingAlongAWallBetweenSideAndBackDiagonal_KeepsTheStride([Values(-1f, 1f)] float side)
        {
            RequireGraphics();
            TestStage.Floor();
            TestStage.Block("Wall", -30f, 30f, -3f, -2f, 3f);
            yield return SpawnEmber(new Vector3(-6f * side, 0f, -1f), -22.5f * side);
            var apart = Vector3.forward * 5f;
            var other = Object.Instantiate(LoadPrefab(EmberPrefabPath), Ember.transform.position + apart, Ember.transform.rotation);
            other.GetComponent<UnitMotorDriver>().enabled = false;
            other.GetComponent<CharacterController>().enabled = false;
            var drivers = new[] { Ember.GetComponent<CharacterAnimationDriver>(), other.GetComponent<CharacterAnimationDriver>() };
            drivers[1].SetRemotePose(true, false, 0f);
            var feet = new List<Transform>();
            foreach (var driver in drivers)
            {
                driver.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                feet.AddRange(new[] { "CC_Base_L_Foot", "CC_Base_R_Foot" }.Select(name =>
                    driver.Animator.GetComponentsInChildren<Transform>(true).First(part => part.name == name)));
            }

            // 몸에 대해 발이 가는 방향(월드 x)으로 놓인 자리.
            var tracks = feet.Select(_ => new List<float>()).ToArray();
            new GameObject("AfterPose").AddComponent<AfterPose>().Measure = () =>
            {
                for (var i = 0; i < feet.Count; i++)
                {
                    tracks[i].Add(feet[i].position.x - drivers[i / 2].transform.position.x);
                }
            };
            HoldKeys(Key.S, side > 0f ? Key.D : Key.A);
            var start = Vector3.zero;
            for (var i = 0; i < FramesFor(1.8f); i++)
            {
                if (i == FramesFor(0.8f))
                {
                    start = Ember.transform.position;
                    foreach (var track in tracks)
                    {
                        track.Clear();
                    }
                }

                yield return null;
                other.transform.position = Ember.transform.position + apart;
            }

            var moved = Ember.transform.position - start;
            Assert.That(moved.x * side, Is.GreaterThan(4f), "벽을 따라 미끄러진다");
            Assert.That(moved.z, Is.EqualTo(0f).Within(0.05f), "벽에 닿아 있다");
            for (var i = 0; i < feet.Count; i++)
            {
                Assert.That(tracks[i].Max() - tracks[i].Min(), Is.GreaterThan(0.42f), (i < 2 ? "내 엠버 " : "다른 PC의 엠버 ") + feet[i].name);
            }
        }

        [UnityTest]
        public IEnumerator Charge_IsNotTurned_AndTheAimComesBack()
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var body = new Body(Ember);
            var chest = body.Root.GetComponentsInChildren<Transform>(true).First(part => part.name == "CC_Base_Spine02");
            var hip = body.Root.GetComponentsInChildren<Transform>(true).First(part => part.name == "CC_Base_Hip");
            yield return Fire(0.3f);
            Assert.That(Ember.GetComponent<EmberKitDriver>().UseSkill1(Ember.transform.forward), Is.True);
            yield return WaitSeconds(0.2f);
            Assert.That(Ember.Kit.IsCharging, Is.True);
            var charging = Quaternion.Inverse(hip.rotation) * chest.rotation;
            Ember.GetComponent<UpperBodyAim>().enabled = false;
            yield return null;
            yield return null;
            Assert.That(Quaternion.Angle(Quaternion.Inverse(hip.rotation) * chest.rotation, charging), Is.LessThan(10f), "돌진 자세 그대로");
            Ember.GetComponent<UpperBodyAim>().enabled = true;
            yield return WaitUntil(() => !Ember.Kit.IsCharging, 1f, "돌진이 끝난다");
            yield return WaitSeconds(0.4f);
            yield return Fire(0.4f);
            Assert.That(body.GunYaw, Is.EqualTo(0f).Within(3f));
        }

        // 같은 직업 셋이 각자 받은 각도로 기운다. 그중 하나는 이 PC의 캐릭터라 받은 값 대신 자기 시점을 쓴다.
        [UnityTest]
        public IEnumerator ThreeEmbers_EachTiltByTheirOwnPitch()
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var up = Object.Instantiate(LoadPrefab(EmberPrefabPath), new Vector3(3f, 0.05f, 0f), Quaternion.identity);
            var down = Object.Instantiate(LoadPrefab(EmberPrefabPath), new Vector3(-3f, 0.05f, 0f), Quaternion.identity);
            var bodies = new[] { new Body(Ember), new Body(up.GetComponent<EmberPlayer>()), new Body(down.GetComponent<EmberPlayer>()) };
            Ember.GetComponent<CharacterAnimationDriver>().SetRemotePose(true, false, 30f);
            up.GetComponent<CharacterAnimationDriver>().SetRemotePose(true, false, -30f);
            down.GetComponent<CharacterAnimationDriver>().SetRemotePose(true, false, 30f);
            yield return WaitSeconds(0.6f);

            Assert.That(bodies[0].GunPitch, Is.EqualTo(0f).Within(4f), "내 캐릭터는 수평을 보고 있다");
            Assert.That(bodies[1].GunPitch, Is.EqualTo(-30f).Within(5f));
            Assert.That(bodies[2].GunPitch, Is.EqualTo(30f).Within(5f));
        }

        public enum Fall
        {
            Standing,
            FrontHit,
            Firing,
            WallAhead,
            WallBehind,
        }

        // 아래를 많이 보다 쓰러지면 머리와 손을 짚고 선 채로 굳던 경우들.
        [UnityTest]
        public IEnumerator Downed_LiesDownOnTheSpot_WhateverThePitch(
            [Values(Fall.Standing, Fall.FrontHit, Fall.Firing, Fall.WallAhead, Fall.WallBehind)] Fall fall,
            [Values(60f, 85f)] float pitch)
        {
            yield return StageForFall(fall);
            yield return GoDown(fall, pitch);
            var result = "골반 높이 " + fallenHip.ToString("F2") + "m, 이동 " + fallenDistance.ToString("F1") + "m";
            TestContext.WriteLine(result);
            // 엎드리면 골반 뼈가 0.37m, 등으로 누우면 0.11m다. 이동은 넘어지며 골반이 옮겨 가는 만큼으로 1m 남짓, 벽을 등지면 2.5m까지다.
            Assert.That(fallenHip, Is.LessThan(0.55f), result);
            Assert.That(fallenDistance, Is.LessThan(3f), result);
        }

        private IEnumerator StageForFall(Fall fall)
        {
            RequireGraphics();
            TestStage.Floor();
            if (fall == Fall.WallAhead)
            {
                TestStage.Block("Wall", -5f, 5f, 0.5f, 1f, 3f);
            }
            else if (fall == Fall.WallBehind)
            {
                TestStage.Block("Wall", -5f, 5f, -0.85f, -0.35f, 3f);
            }

            yield return SpawnEmber(Vector3.zero, runnerJson: "{\"playerReviveDelay\":60}");
            new Body(Ember);
        }

        private float fallenHip;
        private float fallenDistance;

        // pitch를 보며 쓰러져 몸이 멈출 때까지 기다린다.
        private IEnumerator GoDown(Fall fall, float pitch)
        {
            LookDown(pitch);
            yield return WaitSeconds(0.6f);
            if (fall == Fall.Firing)
            {
                yield return Fire(0.4f);
            }

            var unit = Ember.PlayerUnit;
            var ragdoll = Ember.GetComponent<CharacterRagdoll>();
            var hip = ragdoll.Bodies[0].transform;
            var start = hip.position;
            unit.TakeDamage(fall == Fall.FrontHit
                ? new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack, null, -System.Numerics.Vector3.UnitZ)
                : new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
            Assert.That(ragdoll.IsActive, Is.True);
            yield return WaitUntil(() => ragdoll.IsResting, 7f, "몸이 멈춘다");
            fallenHip = hip.position.y;
            fallenDistance = TestStage.Flat(hip.position - start);
        }

        // 내 몸은 1인칭에서 화면 밖이라 애니메이터가 뼈를 다시 쓰지 않는다(이 실행도 그리는 카메라가 없어 같다).
        // 래그돌이 되돌려 놓은 자세에는 이미 보정이 들어 있으므로, 쓰러졌다 일어나기를 되풀이해도 더 돌아가지 않는다.
        [UnityTest]
        public IEnumerator DownedAndRevived_WhileUnseen_DoesNotBendFurther()
        {
            RequireGraphics();
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero, runnerJson: "{\"playerReviveDelay\":60}");
            var bodies = Ember.GetComponent<CharacterRagdoll>().Bodies;
            var chest = bodies.First(b => b.name == "CC_Base_Spine02").transform;
            LookDown(80f);
            yield return WaitSeconds(0.6f);
            var before = Quaternion.identity;
            for (var i = 0; i < 4; i++)
            {
                var unit = Ember.PlayerUnit;
                unit.TakeDamage(new DamageInfo(unit.MaxHealth, DamageKind.NormalAttack));
                yield return WaitSeconds(0.3f);
                unit.Revive(unit.Position, unit.MaxHealth);
                yield return WaitSeconds(0.4f);
                var now = Quaternion.Inverse(Ember.transform.rotation) * chest.rotation;
                if (i == 0)
                {
                    // 첫 쓰러짐에서 숙임이 줄어든 자세(MaxDownedPitch)가 기준이다.
                    before = now;
                    continue;
                }

                var angle = Quaternion.Angle(before, now);
                Assert.That(angle, Is.LessThan(1f), (i + 1) + "번째 부활 뒤");
            }
        }

        private void LookDown(float pitch)
        {
            typeof(PlayerLook).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Ember.GetComponent<PlayerLook>(), pitch);
        }
    }
}
