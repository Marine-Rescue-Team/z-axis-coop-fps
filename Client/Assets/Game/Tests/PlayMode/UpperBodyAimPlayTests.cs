using System;
using System.Collections;
using System.Linq;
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
    }
}
