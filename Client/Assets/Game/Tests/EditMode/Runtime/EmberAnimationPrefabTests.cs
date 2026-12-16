using System.Linq;
using Game.Runtime.Dev;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 엠버 플레이어 프리팹의 몸 애니메이션 연결(#219): 모델, 애니메이터, 층과 마스크, 내 카메라가 그리지 않는 몸 레이어, 무기 자리, 개발용 3인칭 보기.
    public class EmberAnimationPrefabTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        private const string BodyLayerName = "LocalBody";

        private static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [Test]
        public void Driver_HasAnimatorWithControllerAndAvatar()
        {
            var driver = Prefab.GetComponent<CharacterAnimationDriver>();
            Assert.That(driver, Is.Not.Null);
            var animator = driver.Animator;
            Assert.That(animator, Is.Not.Null);
            Assert.That(animator.transform.IsChildOf(Prefab.transform), Is.True);
            Assert.That(animator.avatar, Is.Not.Null);
            Assert.That(animator.avatar.isValid, Is.True);
            Assert.That(animator.applyRootMotion, Is.False);

            var controller = animator.runtimeAnimatorController as AnimatorController;
            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.parameters.Select(p => p.name),
                Is.SupersetOf(new[] { "MoveX", "MoveY", "MoveSpeed", "Charging" }));
            Assert.That(controller.animationClips.Select(c => c.name), Is.SupersetOf(new[]
            {
                "Ember_Idle", "Ember_Forward", "Ember_Backward", "Ember_Right", "Ember_Left", "Ember_IdleFire",
                "Ember_ChargeWide", "Ember_HornCall",
            }));
        }

        [Test]
        public void UpperBodyLayers_AreMaskedOverrideLayers_AboveLocomotion()
        {
            var driver = Prefab.GetComponent<CharacterAnimationDriver>();
            var controller = (AnimatorController)driver.Animator.runtimeAnimatorController;
            var names = controller.layers.Select(l => l.name).ToList();
            var fire = names.IndexOf(driver.FireLayer);
            var gesture = names.IndexOf(driver.GestureLayer);
            Assert.That(fire, Is.GreaterThan(0));
            Assert.That(gesture, Is.GreaterThan(fire), "호령 동작은 쏘기 위에서 상체를 갖는다.");

            foreach (var index in new[] { fire, gesture })
            {
                var layer = controller.layers[index];
                Assert.That(layer.blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
                Assert.That(layer.defaultWeight, Is.EqualTo(0f));
                var mask = layer.avatarMask;
                Assert.That(mask, Is.Not.Null);
                for (var i = 0; i < mask.transformCount; i++)
                {
                    var path = mask.GetTransformPath(i);
                    var upper = path.Contains("/CC_Base_Waist");
                    Assert.That(mask.GetTransformActive(i), Is.EqualTo(upper), path);
                }
            }

            var states = controller.layers[fire].stateMachine.states.Select(s => s.state.name);
            Assert.That(states, Is.SupersetOf(new[] { "FireA", "FireB" }));
            Assert.That(controller.layers[gesture].stateMachine.states.Select(s => s.state.name), Does.Contain("HornCall"));
            Assert.That(controller.layers[0].stateMachine.states.Select(s => s.state.name),
                Is.SupersetOf(new[] { "Locomotion", "Charge" }));
        }

        [Test]
        public void Body_IsOnLocalBodyLayer_ThatOwnCameraCulls()
        {
            var layer = LayerMask.NameToLayer(BodyLayerName);
            Assert.That(layer, Is.GreaterThanOrEqualTo(0));
            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            var renderers = animator.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            foreach (var renderer in renderers)
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(layer), renderer.name);
            }

            // 3인칭 몸에는 총 모델이 없다(소총은 나중에 WeaponSocket에 붙인다).
            Assert.That(renderers.All(r => r is SkinnedMeshRenderer), Is.True);

            var camera = Prefab.GetComponentInChildren<Camera>(true);
            Assert.That(camera.cullingMask & (1 << layer), Is.EqualTo(0));
            // 1인칭 무기 상자는 그대로 내 카메라에 보인다.
            foreach (var renderer in camera.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.Not.EqualTo(0), renderer.name);
            }
        }

        [Test]
        public void WeaponSocket_IsAnEmptyChildOfTheRightHand()
        {
            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            var socket = animator.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Assert.That(socket.parent.name, Is.EqualTo("CC_Base_R_Hand"));
            Assert.That(socket.GetComponentsInChildren<Component>(true).All(c => c is Transform), Is.True);
        }

        [Test]
        public void Model_StandsOnTheCapsuleFloor_FacingForward()
        {
            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            Assert.That(animator.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(Quaternion.Angle(animator.transform.localRotation, Quaternion.identity), Is.LessThan(0.01f));
            var controller = Prefab.GetComponent<CharacterController>();
            var bottom = controller.center.y - controller.height * 0.5f;
            Assert.That(bottom, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void DevThirdPersonView_UsesThePlayerCamera()
        {
            var view = Prefab.GetComponent<DevThirdPersonView>();
            Assert.That(view, Is.Not.Null);
            var serialized = new SerializedObject(view);
            var bindings = serialized.FindProperty("toggleAction.m_SingletonActionBindings");
            Assert.That(bindings.arraySize, Is.EqualTo(1));
            Assert.That(bindings.GetArrayElementAtIndex(0).FindPropertyRelative("m_Path").stringValue, Is.EqualTo("<Keyboard>/f8"));
            var camera = serialized.FindProperty("firstPersonCamera").objectReferenceValue;
            Assert.That(camera, Is.SameAs(Prefab.GetComponentInChildren<Camera>(true)));
        }
    }
}
