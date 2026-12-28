using System.Linq;
using Game.Runtime.Dev;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 엠버 플레이어 프리팹의 몸 애니메이션 연결(#219): 모델, 애니메이터, 층과 마스크, 내 카메라가 그리지 않는 몸 레이어(몸은 Default, 내 몸만 실행 중에 LocalBody), 무기 자리, 개발용 3인칭 보기.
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
                Is.SupersetOf(new[] { "MoveX", "MoveY", "MoveSpeed", "Charging", "Crouched", "AirPhase" }));
            Assert.That(controller.animationClips.Select(c => c.name), Is.SupersetOf(new[]
            {
                "Ember_Idle", "Ember_Forward", "Ember_Backward", "Ember_Right", "Ember_Left", "Ember_IdleFire",
                "Ember_ChargeWide", "Ember_HornCall", "Ember_Jump", "Ember_Falling", "Ember_Landing", "Ember_CrouchIdle",
                "Ember_CrouchForward", "Ember_CrouchBackward", "Ember_CrouchRight", "Ember_CrouchLeft",
            }));
        }

        [Test]
        public void BaseLayer_HasCrouchLocomotionAndAirStates_DrivenByAirPhase()
        {
            // 앉은 이동과 점프·낙하·착지(#230).
            var controller = (AnimatorController)Prefab.GetComponent<CharacterAnimationDriver>().Animator.runtimeAnimatorController;
            Assert.That(controller.parameters.Single(p => p.name == "AirPhase").type, Is.EqualTo(AnimatorControllerParameterType.Int));
            Assert.That(controller.parameters.Single(p => p.name == "Crouched").type, Is.EqualTo(AnimatorControllerParameterType.Bool));
            var states = controller.layers[0].stateMachine.states.Select(s => s.state).ToDictionary(s => s.name);

            var crouch = states["CrouchLocomotion"];
            var tree = crouch.motion as BlendTree;
            Assert.That(tree, Is.Not.Null);
            Assert.That(tree.blendType, Is.EqualTo(BlendTreeType.FreeformDirectional2D));
            Assert.That(crouch.speedParameterActive, Is.True);
            Assert.That(crouch.speedParameter, Is.EqualTo("MoveSpeed"));
            var children = tree.children.ToDictionary(c => c.motion.name, c => c.position);
            Assert.That(children["Ember_CrouchIdle"], Is.EqualTo(Vector2.zero));
            Assert.That(children["Ember_CrouchForward"], Is.EqualTo(Vector2.up));
            Assert.That(children["Ember_CrouchBackward"], Is.EqualTo(Vector2.down));
            Assert.That(children["Ember_CrouchRight"], Is.EqualTo(Vector2.right));
            Assert.That(children["Ember_CrouchLeft"], Is.EqualTo(Vector2.left));
            foreach (var clip in tree.children.Select(c => c.motion).OfType<AnimationClip>())
            {
                Assert.That(clip.isLooping, Is.True, clip.name);
            }

            Assert.That(states["Jump"].motion.name, Is.EqualTo("Ember_Jump"));
            Assert.That(states["Fall"].motion.name, Is.EqualTo("Ember_Falling"));
            Assert.That(states["Land"].motion.name, Is.EqualTo("Ember_Landing"));
            Assert.That(((AnimationClip)states["Jump"].motion).isLooping, Is.False);
            Assert.That(((AnimationClip)states["Fall"].motion).isLooping, Is.True);
            Assert.That(((AnimationClip)states["Land"].motion).isLooping, Is.False);
            // 점프 동작의 길이는 계산(jumpLength)과 같다.
            Assert.That(((AnimationClip)states["Jump"].motion).length,
                Is.EqualTo(CharacterAnimationSettings.Default.jumpLength).Within(0.01f));

            // 공중 상태로는 AirPhase 값으로만 들어간다. 땅 위의 두 이동 상태와 착지에서 점프·낙하로 갈 수 있다.
            AnimatorStateTransition To(string from, string to) =>
                states[from].transitions.Single(t => t.destinationState == states[to]);
            bool OnPhase(AnimatorStateTransition t, CharacterAirPhase phase) => !t.hasExitTime && t.conditions.Any(c =>
                c.parameter == "AirPhase" && c.mode == AnimatorConditionMode.Equals && (int)c.threshold == (int)phase);
            foreach (var from in new[] { "Locomotion", "CrouchLocomotion", "Land" })
            {
                Assert.That(OnPhase(To(from, "Jump"), CharacterAirPhase.Jump), Is.True, from);
                Assert.That(OnPhase(To(from, "Fall"), CharacterAirPhase.Fall), Is.True, from);
            }

            Assert.That(OnPhase(To("Jump", "Fall"), CharacterAirPhase.Fall), Is.True);
            Assert.That(OnPhase(To("Fall", "Jump"), CharacterAirPhase.Jump), Is.True, "착지 스텝에 다시 뛴 점프");

            // 낙하로 섞이는 도중에 착지·땅으로 바뀌면 낙하 쪽의 전환(Fall → Land, Fall → Locomotion)이 끊고 들어온다.
            // 끊지 못하면 땅 위에서 낙하 자세가 전환 시간만큼 섞였다 빠진다.
            foreach (var from in new[] { "Locomotion", "CrouchLocomotion", "Land" })
            {
                Assert.That(To(from, "Fall").interruptionSource, Is.EqualTo(TransitionInterruptionSource.Destination), from);
            }
            Assert.That(OnPhase(To("Jump", "Land"), CharacterAirPhase.Land), Is.True);
            Assert.That(OnPhase(To("Fall", "Land"), CharacterAirPhase.Land), Is.True);
            Assert.That(OnPhase(To("Land", "Locomotion"), CharacterAirPhase.Ground), Is.True);
            Assert.That(OnPhase(To("Land", "CrouchLocomotion"), CharacterAirPhase.Ground), Is.True);
            // 착지·앉기·일어서기로 섞이는 동안에 뛰면 점프가 그 전환을 끊는다. 끊지 못하면 점프 클립이 전환이 끝난 뒤에야 시작해
            // 이미 흐르는 점프 시간(jumpLength)에 뒷부분이 잘린다.
            foreach (var (from, to) in new[]
                     {
                         ("Land", "Locomotion"), ("Land", "CrouchLocomotion"), ("Locomotion", "CrouchLocomotion"), ("CrouchLocomotion", "Locomotion"),
                     })
            {
                Assert.That(To(from, to).interruptionSource, Is.EqualTo(TransitionInterruptionSource.Destination), from + " -> " + to);
                Assert.That(To(to, "Jump"), Is.Not.Null, to + "에서 점프로 갈 수 있다");
            }

            Assert.That(To("Locomotion", "CrouchLocomotion").conditions.Single().mode, Is.EqualTo(AnimatorConditionMode.If));
            Assert.That(To("CrouchLocomotion", "Locomotion").conditions.Single().mode, Is.EqualTo(AnimatorConditionMode.IfNot));
        }

        // 여덟 방향(#302): 섞인 두 클립의 걸음이 어긋나거나 서로 반대로 걸으면 발이 가는 방향으로 뻗는 폭이 줄거나 걸음마다 달라진다.
        // 고치기 전 대각선의 가장 짧은 걸음은 서기 앞쪽 0.23m, 뒤쪽 0.04m였다. 곧은 방향은 뒷걸음이 0.40m로 가장 짧다. 몸을 기준으로 두 발이 서로 반대로 움직이는지도 본다.
        [Test]
        public void EveryDirection_StepsWithBothFeetInTurn_AlongTheMove([Values(false, true)] bool crouched,
            [Values(-1, 0, 1)] int right, [Values(-1, 0, 1)] int forward)
        {
            if (right == 0 && forward == 0)
            {
                return;
            }

            const float dt = 1f / 60f;
            var move = new Vector3(right, 0f, forward).normalized;
            var instance = Object.Instantiate(Prefab);
            try
            {
                var animator = instance.GetComponent<CharacterAnimationDriver>().Animator;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.SetFloat("MoveX", move.x);
                animator.SetFloat("MoveY", move.z);
                animator.SetFloat("MoveSpeed", 1f);
                animator.SetBool("Crouched", crouched);
                var bones = animator.GetComponentsInChildren<Transform>(true);
                var feet = new[] { "CC_Base_L_Foot", "CC_Base_R_Foot" }.Select(name => bones.Single(b => b.name == name)).ToArray();
                for (var i = 0; i < 60; i++)
                {
                    animator.Update(dt);
                }

                // 클립 한 바퀴(2초). 한 걸음 주기는 서기 0.67초, 앉기 0.8초다.
                var reach = new float[2, 120];
                for (var i = 0; i < 120; i++)
                {
                    animator.Update(dt);
                    for (var foot = 0; foot < 2; foot++)
                    {
                        reach[foot, i] = Vector3.Dot(animator.transform.InverseTransformPoint(feet[foot].position), move);
                    }
                }

                var cycle = crouched ? 48 : 41;
                for (var start = 0; start + cycle <= 120; start++)
                {
                    for (var foot = 0; foot < 2; foot++)
                    {
                        var step = Enumerable.Range(start, cycle).Select(i => reach[foot, i]).ToArray();
                        Assert.That(step.Max() - step.Min(), Is.GreaterThan(right != 0 && forward != 0 ? 0.42f : 0.39f), "발 " + foot + ", " + start + "프레임부터의 보폭");
                    }
                }

                float left = 0f, rightMean = 0f, together = 0f;
                for (var i = 0; i < 120; i++)
                {
                    left += reach[0, i] / 120f;
                    rightMean += reach[1, i] / 120f;
                }

                for (var i = 0; i < 120; i++)
                {
                    together += (reach[0, i] - left) * (reach[1, i] - rightMean);
                }

                Assert.That(together, Is.LessThan(0f), "두 발이 번갈아 나간다");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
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
                Is.SupersetOf(new[] { "Locomotion", "Charge", "CrouchLocomotion", "Jump", "Fall", "Land" }));
        }

        [Test]
        public void Body_IsNotBakedAsLocal_AndOwnCameraCullsTheLocalBodyLayer()
        {
            // 몸은 프리팹에서 누구의 것도 아니다(Default). 내 캐릭터의 몸만 실행 중에 LocalBody로 옮긴다(PlayerLocality, PlayerLocalityTests).
            var layer = LayerMask.NameToLayer(BodyLayerName);
            Assert.That(layer, Is.GreaterThanOrEqualTo(0));
            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            var renderers = animator.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            foreach (var renderer in renderers)
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(PlayerLocality.OtherBodyLayer), renderer.name);
            }

            // 3인칭 몸의 렌더러는 몸(스킨)과 WeaponSocket 아래의 무기뿐이다(#236).
            var socket = animator.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Assert.That(renderers.Where(r => !(r is SkinnedMeshRenderer)).All(r => r.transform.IsChildOf(socket)), Is.True);

            var camera = Prefab.GetComponentInChildren<Camera>(true);
            Assert.That(camera.cullingMask & (1 << layer), Is.EqualTo(0));
            Assert.That(camera.cullingMask & (1 << PlayerLocality.OtherBodyLayer), Is.Not.EqualTo(0), "남의 몸은 내 카메라에 보인다");
            // 1인칭 무기는 그대로 내 카메라에 보인다.
            var firstPerson = camera.GetComponentsInChildren<Renderer>(true);
            Assert.That(firstPerson, Is.Not.Empty);
            foreach (var renderer in firstPerson)
            {
                Assert.That(camera.cullingMask & (1 << renderer.gameObject.layer), Is.Not.EqualTo(0), renderer.name);
            }
        }

        [Test]
        public void WeaponSocket_IsAChildOfTheRightHand_HoldingTheRifleOnTheBodyLayer()
        {
            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            var socket = animator.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Assert.That(socket.parent.name, Is.EqualTo("CC_Base_R_Hand"));

            // 소켓 아래의 무기(#236): 렌더러가 있고, 몸과 같이 프리팹에서는 누구의 것도 아니다(Default).
            // 내 캐릭터의 것만 실행 중에 PlayerLocality가 몸과 함께 LocalBody로 옮긴다(PlayerLocalityTests).
            Assert.That(socket.GetComponentsInChildren<MeshRenderer>(true), Is.Not.Empty);
            foreach (var renderer in socket.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.gameObject.layer, Is.EqualTo(PlayerLocality.OtherBodyLayer), renderer.name);
            }

            // 소켓 자체는 렌더러도 충돌체도 없는 손의 자리다(Default). 충돌 상자는 무기(Ember_Rifle) 뿌리에 있고 그쪽이 Ignore Raycast다(#269).
            Assert.That(socket.GetComponent<Renderer>(), Is.Null);
            Assert.That(socket.GetComponent<Collider>(), Is.Null);
            Assert.That(socket.gameObject.layer, Is.EqualTo(0));
        }

        [Test]
        public void FirstPersonRifle_MuzzleIsWiredToWeaponFeedback()
        {
            // 1인칭 무기(#236, #245): WeaponModel 아래 1인칭 모델의 움직이는 총에 붙은 WeaponAnchor(3인칭 무기 모델과 같은 틀:
            // 손잡이 원점, +Z 총구, 크기 1)가 재장전·폭주 표시의 자리이고, 그 아래 Muzzle이 총구 표시의 시작점이다.
            var camera = Prefab.GetComponentInChildren<Camera>(true);
            var weaponModel = camera.transform.Find("WeaponModel");
            Assert.That(weaponModel, Is.Not.Null);
            Assert.That(weaponModel.GetComponentsInChildren<MeshRenderer>(true), Is.Not.Empty);

            var feedback = new SerializedObject(Prefab.GetComponent<PlayerWeaponFeedback>());
            var muzzle = (Transform)feedback.FindProperty("muzzle").objectReferenceValue;
            Assert.That(muzzle, Is.Not.Null);
            Assert.That(muzzle.name, Is.EqualTo("Muzzle"));
            Assert.That(muzzle.IsChildOf(weaponModel), Is.True);

            // 남의 캐릭터의 총구는 3인칭 몸의 손에 든 무기의 것이다(#193).
            var otherMuzzle = (Transform)feedback.FindProperty("thirdPersonMuzzle").objectReferenceValue;
            Assert.That(otherMuzzle, Is.Not.Null);
            Assert.That(otherMuzzle.name, Is.EqualTo("Muzzle"));
            Assert.That(otherMuzzle.IsChildOf(Prefab.GetComponent<CharacterAnimationDriver>().Animator.transform), Is.True);

            var anchor = (Transform)feedback.FindProperty("weaponAnchor").objectReferenceValue;
            Assert.That(anchor, Is.Not.Null);
            Assert.That(anchor.name, Is.EqualTo("WeaponAnchor"));
            Assert.That(anchor.parent.name, Is.EqualTo("Ember_Rifle"), "애니메이션으로 움직이는 1인칭 총을 따라간다.");
            Assert.That(anchor.parent.GetComponent<MeshRenderer>(), Is.Not.Null);
            Assert.That(anchor.IsChildOf(weaponModel), Is.True);
            Assert.That(muzzle.parent, Is.EqualTo(anchor));
            Assert.That(anchor.lossyScale.x, Is.EqualTo(1f).Within(1e-3f));
            var kitFeedback = new SerializedObject(Prefab.GetComponent<EmberKitFeedback>());
            Assert.That(kitFeedback.FindProperty("weaponAnchor").objectReferenceValue, Is.EqualTo(anchor));

            // 남의 캐릭터의 폭주 표시는 3인칭 몸의 무기에 붙는다(#195). 1인칭과 같은 틀이라 같은 프리팹이 맞는다.
            var otherWeapon = (Transform)kitFeedback.FindProperty("thirdPersonWeaponAnchor").objectReferenceValue;
            Assert.That(otherWeapon, Is.EqualTo(otherMuzzle.parent));
            Assert.That(otherWeapon.lossyScale.x, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(Vector3.Distance(otherWeapon.InverseTransformPoint(otherMuzzle.position),
                anchor.InverseTransformPoint(muzzle.position)), Is.LessThan(1e-3f));
        }

        [Test]
        public void FirstPersonModel_RestPoseInPrefabIsTheFirstIdleFrame()
        {
            // 플레이하지 않을 때(에디터의 Game 뷰, 프리팹 화면)에도 팔과 무기가 플레이 때의 대기 자세로 보이게,
            // 대기 클립의 첫 프레임을 프리팹에 구워 둔다(#245). 모델이나 대기 클립을 바꾸면 다시 구워야 한다.
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Prefab);
            try
            {
                var animator = instance.GetComponent<FirstPersonAnimationDriver>().Animator;
                var idle = animator.runtimeAnimatorController.animationClips.First(c => c.name.ToLowerInvariant().Contains("idle"));
                var bones = animator.GetComponentsInChildren<Transform>(true);
                var positions = bones.Select(b => b.localPosition).ToArray();
                var rotations = bones.Select(b => b.localRotation).ToArray();

                idle.SampleAnimation(animator.gameObject, 0f);

                for (var i = 0; i < bones.Length; i++)
                {
                    Assert.That(Vector3.Distance(positions[i], bones[i].localPosition), Is.LessThan(1e-4f), bones[i].name + " 위치");
                    Assert.That(Quaternion.Angle(rotations[i], bones[i].localRotation), Is.LessThan(0.1f), bones[i].name + " 회전");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void FirstPersonModel_HasAnimatorDrivenByDriver_WithClipsThatBindToTheModel()
        {
            // 1인칭 팔과 무기(#245): 대기·이동 블렌드, 쏘기 층의 FireA·FireB, 맨 위 재장전 층의 Reload(위치를 ReloadTime으로 정한다).
            var driver = Prefab.GetComponent<FirstPersonAnimationDriver>();
            Assert.That(driver, Is.Not.Null);
            var animator = driver.Animator;
            Assert.That(animator, Is.Not.Null);
            var camera = Prefab.GetComponentInChildren<Camera>(true);
            Assert.That(animator.transform.IsChildOf(camera.transform.Find("WeaponModel")), Is.True);
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(camera.GetComponentInChildren<SkinnedMeshRenderer>(true), Is.Not.Null, "팔(스킨)이 1인칭 카메라 아래에 있다.");

            var controller = (AnimatorController)animator.runtimeAnimatorController;
            Assert.That(controller, Is.Not.Null);
            var names = controller.layers.Select(l => l.name).ToList();
            var fire = names.IndexOf(driver.FireLayer);
            var reload = names.IndexOf(driver.ReloadLayer);
            Assert.That(fire, Is.GreaterThan(0));
            Assert.That(reload, Is.GreaterThan(fire), "재장전이 쏘기 위에서 팔을 갖는다.");
            foreach (var index in new[] { fire, reload })
            {
                Assert.That(controller.layers[index].blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
                Assert.That(controller.layers[index].defaultWeight, Is.EqualTo(0f));
            }

            var reloadState = controller.layers[reload].stateMachine.states.Select(s => s.state).Single(s => s.name == "Reload");
            Assert.That(reloadState.timeParameterActive, Is.True);
            Assert.That(reloadState.timeParameter, Is.EqualTo("ReloadTime"));
            Assert.That(((AnimationClip)reloadState.motion).isLooping, Is.False, "진행 1이 클립 끝이어야 한다(반복하면 처음으로 돌아간다).");
            var fireStates = controller.layers[fire].stateMachine.states.Select(s => s.state.name);
            Assert.That(fireStates, Is.SupersetOf(new[] { "FireA", "FireB" }));
            var locomotion = (BlendTree)controller.layers[0].stateMachine.defaultState.motion;
            Assert.That(locomotion.blendParameter, Is.EqualTo("Move"));
            Assert.That(locomotion.children.Select(c => c.motion.name), Is.EqualTo(new[] { "Ember_FirstPerson_Idle", "Ember_FirstPerson_Move" }));

            // 클립의 모든 곡선이 이 애니메이터 아래의 오브젝트를 가리킨다(경로가 어긋나면 팔이 움직이지 않는다).
            foreach (var clip in controller.animationClips.Distinct())
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    Assert.That(animator.transform.Find(binding.path), Is.Not.Null, clip.name + ": " + binding.path);
                }
            }

            // 탄창은 재장전 동작에서 움직인다.
            var reloadClip = (AnimationClip)reloadState.motion;
            Assert.That(AnimationUtility.GetCurveBindings(reloadClip).Any(b => b.path.EndsWith("/Magazine")), Is.True);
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
        public void HornCallClip_HasReleaseEvent_ThatTheAnimatorObjectReceives()
        {
            // 클립 이벤트는 모델 임포트 설정에 있다(FBX는 그대로). 이벤트 함수는 애니메이터가 있는 오브젝트의 컴포넌트에서 찾는다.
            var clip = AssetDatabase.LoadAllAssetsAtPath("Assets/Game/Art/Characters/Ember/Animations/Ember_HornCall.fbx")
                .OfType<AnimationClip>().Single(c => !c.name.StartsWith("__preview"));
            var events = clip.events.Where(e => e.functionName == EmberAnimationEvents.HornCallReleaseEvent).ToArray();
            Assert.That(events, Has.Length.EqualTo(1));
            Assert.That(events[0].time, Is.GreaterThan(0f).And.LessThan(clip.length));
            // 효과가 걸리는 시각(팔이 내려오는 순간). PR(#225) 본문에서 기획 확인을 요청한 값이라 옮기면 이 테스트와 기획 확인을 함께 고친다.
            Assert.That(events[0].time, Is.EqualTo(0.77f).Within(0.01f));

            var animator = Prefab.GetComponent<CharacterAnimationDriver>().Animator;
            var receivers = animator.GetComponents<MonoBehaviour>()
                .Where(b => b.GetType().GetMethod(events[0].functionName, System.Type.EmptyTypes) != null).ToArray();
            Assert.That(receivers, Has.Length.EqualTo(1));
            Assert.That(receivers[0], Is.InstanceOf<EmberAnimationEvents>());

            // 내 몸은 내 카메라에 보이지 않아도 이벤트가 와야 하므로 애니메이터를 통째로 멈추는 컬링은 쓰지 않는다.
            Assert.That(animator.cullingMode, Is.Not.EqualTo(AnimatorCullingMode.CullCompletely));

            // 효과는 코어가 건다(#195). 보이는 순간과 같도록 시전 시간은 이벤트 시각과 같아야 한다.
            var kit = AssetDatabase.LoadAssetAtPath<Game.Data.EmberKitAsset>("Assets/Game/Data/Heroes/EmberKit.asset");
            Assert.That(kit.ToDefinition().HornCallWindUp, Is.EqualTo(events[0].time).Within(0.001f));
        }

        [Test]
        public void FirstPersonHornCallClip_HasReleaseEventAtTheStrike_OnTheTopLayer_ThatTheArmsReceive()
        {
            // 1인칭 팔의 방울 호령(#261). 이 이벤트(팔을 내리치는 순간)와 같은 시각에 효과가 걸린다.
            var driver = Prefab.GetComponent<FirstPersonAnimationDriver>();
            var animator = driver.Animator;
            var controller = (AnimatorController)animator.runtimeAnimatorController;
            var names = controller.layers.Select(l => l.name).ToList();
            var horn = names.IndexOf(driver.HornCallLayer);
            Assert.That(horn, Is.EqualTo(names.Count - 1), "호령은 맨 위에서 쏘기·재장전 동작을 덮는다.");
            Assert.That(controller.layers[horn].blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
            Assert.That(controller.layers[horn].defaultWeight, Is.EqualTo(0f));
            var stateMachine = controller.layers[horn].stateMachine;
            Assert.That(stateMachine.defaultState.motion, Is.Null, "켜질 때 호령 클립을 틀어 이벤트를 보내지 않게 빈 상태에서 시작한다.");
            var hornState = stateMachine.states.Select(s => s.state).Single(s => s.name == "HornCall");
            var clip = (AnimationClip)hornState.motion;
            Assert.That(clip.name, Is.EqualTo("Ember_FirstPerson_HornCall"));
            Assert.That(clip.isLooping, Is.False);
            Assert.That(clip.length, Is.EqualTo(FirstPersonAnimationSettings.Default.hornCallLength).Within(0.01f));

            var events = clip.events.Where(e => e.functionName == EmberAnimationEvents.HornCallReleaseEvent).ToArray();
            Assert.That(events, Has.Length.EqualTo(1));
            // 왼팔이 가장 빨리 내려와 멈추는 프레임(2~41프레임 클립의 25프레임). 3인칭 클립의 이벤트와 같은 시각이다.
            Assert.That(events[0].time, Is.EqualTo(0.77f).Within(0.01f));
            var kit = AssetDatabase.LoadAssetAtPath<Game.Data.EmberKitAsset>("Assets/Game/Data/Heroes/EmberKit.asset");
            Assert.That(kit.ToDefinition().HornCallWindUp, Is.EqualTo(events[0].time).Within(0.001f));

            var receivers = animator.GetComponents<MonoBehaviour>()
                .Where(b => b.GetType().GetMethod(events[0].functionName, System.Type.EmptyTypes) != null).ToArray();
            Assert.That(receivers, Has.Length.EqualTo(1));
            Assert.That(receivers[0], Is.InstanceOf<EmberAnimationEvents>());
            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate));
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
            var rig = Prefab.GetComponent<ThirdPersonViewRig>();
            Assert.That(rig, Is.Not.Null);
            Assert.That(serialized.FindProperty("rig").objectReferenceValue, Is.SameAs(rig));
            Assert.That(rig.FirstPersonCamera, Is.SameAs(Prefab.GetComponentInChildren<Camera>(true)));
        }

        [Test]
        public void ChargeThirdPersonView_UsesTheZoomView_WhichUsesTheRigAndTheDitherShader()
        {
            var charge = Prefab.GetComponent<ChargeThirdPersonView>();
            var zoom = Prefab.GetComponent<ThirdPersonZoomView>();
            Assert.That(charge, Is.Not.Null);
            Assert.That(zoom, Is.Not.Null);
            Assert.That(new SerializedObject(charge).FindProperty("zoom").objectReferenceValue, Is.SameAs(zoom));
            var serialized = new SerializedObject(zoom);
            Assert.That(serialized.FindProperty("rig").objectReferenceValue, Is.SameAs(Prefab.GetComponent<ThirdPersonViewRig>()));
            var shader = serialized.FindProperty("ditherShader").objectReferenceValue as Shader;
            Assert.That(shader, Is.Not.Null, "referenced so it ships in builds");
            Assert.That(shader.name, Is.EqualTo("Hidden/Game/LitDitherFade"));
            Assert.That(shader.isSupported, Is.True);
            Assert.That(charge.Settings.bodyFadeEnd, Is.LessThan(charge.Settings.Offset.magnitude));
            // 몸(내 몸 층)과 1인칭 팔·무기는 URP Lit이라 화면 점으로 섞을 수 있다.
            foreach (var renderer in Prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    Assert.That(material.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"), renderer.name);
                }
            }
        }

        [Test]
        public void ChargeBodyEffect_IsShownInMyOwnThirdPerson()
        {
            var feedback = Prefab.GetComponent<EmberKitFeedback>();
            Assert.That(new SerializedObject(feedback).FindProperty("chargeBodyShownInOwnThirdPerson").boolValue, Is.True);
        }
    }
}
