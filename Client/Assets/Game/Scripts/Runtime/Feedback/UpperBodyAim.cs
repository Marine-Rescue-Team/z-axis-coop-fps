using System.Linq;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 3인칭 몸의 상체와 총을 보는 방향으로 돌린다(#300). 애니메이터가 자세를 쓴 뒤(LateUpdate) 골반과 척추 세 마디, 목·머리 세 마디를 돌린다. 계산은 UpperBodyAimPose.
    /// <list type="bullet">
    /// <item>좌우: 옆걸음 클립은 골반을 틀고 척추로 되돌려 정면을 보는데, 쏘기·재장전·호령 층이 그 척추를 덮어 상체가 골반을 따라 돈다.
    /// 세 층의 무게만큼 골반이 실제로 돈 회전을 되돌린다. 층이 없으면(걷기만 하면) 클립 그대로다.
    /// 되돌리는 각도의 일부(hipShare)는 골반이 돌아 맡고 허벅지를 그만큼 거꾸로 돌려, 다리는 걷는 방향 그대로이고 허리가 덜 꺾인다.</item>
    /// <item>위아래: 보는 각도(CharacterAnimationDriver.LookPitch)만큼 기울인다. 호령 층의 무게만큼은 뺀다.</item>
    /// <item>돌진 중에는 뺀다. 애니메이터가 꺼진 동안(쓰러짐의 래그돌)은 뼈를 건드리지 않고, 다시 켜지면 0에서 들어온다.</item>
    /// <item>쓰러지는 순간에는 숙인 각도를 MaxDownedPitch까지만 남긴다. 깊이 숙인 채 래그돌이 되면 두 다리와 머리·손으로 버티고 선 채 굳는다.
    /// 래그돌은 Downed에서 자세를 가져가므로, 그보다 늘 먼저 오는 Damaged(이미 쓰러진 상태)에서 고친다.</item>
    /// </list>
    /// CharacterAnimationDriver가 켜질 때 붙인다(그래픽이 없는 서버에는 붙이지 않는다). 엠버 뼈를 찾지 못하면 아무 일도 하지 않는다.
    /// 다른 LateUpdate가 모두 보정된 자세를 읽도록 먼저 돈다. 복제 엠버는 LateUpdate에서 받은 값으로 쓰러지기도 하는데, 그때도 보이던 자세에서 무너진다.
    /// Update에서 총구와 탄창 자리를 읽는 쪽(총구 효과, 떨어지는 탄창)은 앞 프레임에 화면에 나온, 보정된 자세를 읽는다.
    /// 몸 모델의 뼈만 돌리므로 판정(캡슐, HeadHitbox)과 1인칭 팔, 사격 레이는 바뀌지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class UpperBodyAim : MonoBehaviour
    {
        private const int Hip = 0;
        private const int FirstThigh = 1;
        private const int FirstSpine = 3;
        private const int FirstNeck = 6;

        // 도. 쓰러지는 순간 남기는 숙임. 45°까지는 저절로 눕고 50°부터 선 채로 굳는 일이 있어(#300에서 잼) 여유를 두었다.
        private const float MaxDownedPitch = 30f;

        // 부모에서 자식 순서. 골반, 두 허벅지, 척추 셋, 목과 머리 셋이다.
        private static readonly string[] BoneNames =
        {
            "CC_Base_Hip", "CC_Base_L_Thigh", "CC_Base_R_Thigh",
            "CC_Base_Waist", "CC_Base_Spine01", "CC_Base_Spine02",
            "CC_Base_NeckTwist01", "CC_Base_NeckTwist02", "CC_Base_Head",
        };

        private CharacterAnimationDriver driver;
        private Quaternion hipRest;
        private Transform[] bones;
        private Quaternion[] clipPose;
        private Quaternion[] writtenPose;
        private bool written;

        // 마지막으로 쓴 보정의 입력. 쓰러지는 순간 숙임만 줄여 다시 쓴다.
        private float writtenFire;
        private float writtenReload;
        private float writtenHornCall;
        private float writtenPitch;
        private float writtenWeight;

        private UnitLink link;
        private IUnitView view;

        /// <summary>돌진과 래그돌에서 빠지고 들어오는 정도, 0~1. 확인용.</summary>
        internal float Weight { get; private set; }

        /// <summary>뼈를 찾고 골반의 기본 자세를 스킨 메시의 바인드 자세에서 얻는다(지금 자세와 상관없다).</summary>
        internal void Initialize(CharacterAnimationDriver animationDriver)
        {
            driver = animationDriver;
            if (driver.Animator == null)
            {
                return;
            }

            var root = driver.Animator.transform;
            var all = root.GetComponentsInChildren<Transform>(true);
            var found = BoneNames.Select(name => all.FirstOrDefault(bone => bone.name == name)).ToArray();
            var hip = found[Hip];
            var skin = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(part => part.sharedMesh != null && part.bones.Contains(hip));
            if (hip == null || skin == null || found.Contains(null))
            {
                return;
            }

            var bind = skin.sharedMesh.bindposes[System.Array.IndexOf(skin.bones, hip)];
            hipRest = Quaternion.Inverse(root.rotation) * skin.transform.rotation * bind.inverse.rotation;
            bones = found;
            clipPose = new Quaternion[bones.Length];
            writtenPose = new Quaternion[bones.Length];
            Listen();
        }

        private void Listen()
        {
            OnDestroy();
            link = GetComponent<UnitLink>();
            if (link == null)
            {
                return;
            }

            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.View != null)
            {
                OnLinkBound(link);
            }
        }

        private void OnDestroy()
        {
            if (link != null)
            {
                link.Bound -= OnLinkBound;
                link.Unbound -= OnLinkUnbound;
                OnLinkUnbound(link);
            }
        }

        private void OnLinkBound(UnitLink boundLink)
        {
            OnLinkUnbound(boundLink);
            view = boundLink.View;
            view.Damaged += OnDamaged;
        }

        private void OnLinkUnbound(UnitLink unboundLink)
        {
            if (view != null)
            {
                view.Damaged -= OnDamaged;
            }

            view = null;
        }

        private void OnDamaged()
        {
            if (view.State != Game.Core.UnitLifeState.Downed || writtenPitch * writtenWeight <= MaxDownedPitch || !IsStillWritten())
            {
                return;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = clipPose[i];
            }

            Write(writtenFire, writtenReload, writtenHornCall, MaxDownedPitch / writtenWeight, writtenWeight);
        }

        private void LateUpdate()
        {
            Apply(Time.deltaTime);
        }

        /// <summary>애니메이터가 이번 프레임에 쓴 자세를 보정한다. LateUpdate가 부르고, 테스트는 직접 부른다.</summary>
        internal void Apply(float dt)
        {
            if (bones == null)
            {
                return;
            }

            if (!driver.isActiveAndEnabled || !driver.Animator.isActiveAndEnabled)
            {
                // 앞에 쓴 자세는 잊지 않는다. 래그돌은 보정된 자세를 되돌려 놓고, 몸이 화면 밖이면 애니메이터가 그 위에 다시 쓰지 않는다.
                Weight = 0f;
                return;
            }

            var settings = driver.AimSettings;
            var state = driver.State;
            var blendTime = state.Charging ? settings.blendOutTime : settings.blendInTime;
            var target = state.Charging ? 0f : 1f;
            Weight = blendTime > 0f ? Mathf.MoveTowards(Weight, target, dt / blendTime) : target;
            if (IsStillWritten())
            {
                return;
            }

            written = Weight > 0f;
            if (written)
            {
                Write(state.FireWeight, state.ReloadWeight, state.HornCallWeight, driver.LookPitch * (1f - state.HornCallWeight), Weight);
            }
        }

        // 지금 뼈의 자세(클립)를 기억하고 그 위에 보정을 쓴다.
        private void Write(float fire, float reload, float hornCall, float pitch, float weight)
        {
            writtenFire = fire;
            writtenReload = reload;
            writtenHornCall = hornCall;
            writtenPitch = pitch;
            writtenWeight = weight;
            var settings = driver.AimSettings;
            var root = driver.Animator.transform.rotation;
            var toRoot = Quaternion.Inverse(root);
            var hipTurn = toRoot * bones[Hip].rotation * Quaternion.Inverse(hipRest);
            var pose = UpperBodyAimPose.Solve(settings, hipTurn, fire, reload, hornCall, pitch, weight);
            for (var i = 0; i < bones.Length; i++)
            {
                clipPose[i] = bones[i].localRotation;
            }

            // 골반만 돌리고 다리는 클립의 방향으로 되돌린다.
            Turn(bones[Hip], pose.Hip, root, toRoot);
            for (var i = FirstThigh; i < FirstSpine; i++)
            {
                Turn(bones[i], Quaternion.Inverse(pose.Hip), root, toRoot);
            }

            for (var i = FirstSpine; i < FirstNeck; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.SpineTwist, settings.twistShare[i - FirstSpine]), root, toRoot);
            }

            for (var i = FirstSpine; i < FirstNeck; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Pitch, settings.pitchShare[i - FirstSpine]), root, toRoot);
            }

            for (var i = FirstNeck; i < bones.Length; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Neck, 1f / (bones.Length - FirstNeck)), root, toRoot);
            }

            for (var i = 0; i < bones.Length; i++)
            {
                writtenPose[i] = bones[i].localRotation;
            }
        }

        // 앞 프레임에 보정한 자세가 그대로인지. 애니메이터는 몸이 화면 밖이거나(내 몸은 1인칭에서 늘 그렇다) 시간이 멈추면 뼈를 다시 쓰지 않는다. 그때 또 돌리면 보정이 쌓인다.
        private bool IsStillWritten()
        {
            if (!written)
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i].localRotation.Equals(writtenPose[i]) && !writtenPose[i].Equals(clipPose[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void Turn(Transform bone, Quaternion turn, Quaternion root, Quaternion toRoot)
        {
            bone.rotation = root * turn * toRoot * bone.rotation;
        }
    }
}
