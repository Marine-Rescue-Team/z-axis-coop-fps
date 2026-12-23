using System.Linq;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 3인칭 몸의 상체와 총을 보는 방향으로 돌린다(#300). 애니메이터가 자세를 쓴 뒤(LateUpdate) 척추 세 마디와 목·머리 세 마디를 돌린다. 계산은 UpperBodyAimPose.
    /// <list type="bullet">
    /// <item>좌우: 옆걸음 클립은 골반을 틀고 척추로 되돌려 정면을 보는데, 쏘기·재장전 층이 그 척추를 덮어 상체가 골반을 따라 돈다.
    /// 두 층의 무게만큼 골반이 실제로 돈 회전을 되돌린다. 층이 없으면(걷기만 하면) 클립 그대로다.</item>
    /// <item>위아래: 보는 각도(CharacterAnimationDriver.LookPitch)만큼 기울인다.</item>
    /// <item>돌진 중에는 뺀다. 호령 층은 그 무게만큼 뺀다. 애니메이터가 꺼진 동안(쓰러짐의 래그돌)은 뼈를 건드리지 않고, 다시 켜지면 0에서 들어온다.</item>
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
        private const string HipName = "CC_Base_Hip";
        private const int SpineCount = 3;

        // 부모에서 자식 순서. 앞의 셋이 척추, 뒤의 셋이 목과 머리다.
        private static readonly string[] BoneNames =
        {
            "CC_Base_Waist", "CC_Base_Spine01", "CC_Base_Spine02",
            "CC_Base_NeckTwist01", "CC_Base_NeckTwist02", "CC_Base_Head",
        };

        private CharacterAnimationDriver driver;
        private Transform hip;
        private Quaternion hipRest;
        private Transform[] bones;
        private Quaternion[] clipPose;
        private Quaternion[] writtenPose;
        private bool written;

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
            hip = all.FirstOrDefault(bone => bone.name == HipName);
            var found = BoneNames.Select(name => all.FirstOrDefault(bone => bone.name == name)).ToArray();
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
            var applied = Weight * (1f - state.HornCallWeight);
            if (IsStillWritten())
            {
                return;
            }

            written = applied > 0f;
            if (!written)
            {
                return;
            }

            var root = driver.Animator.transform.rotation;
            var toRoot = Quaternion.Inverse(root);
            var hipTurn = toRoot * hip.rotation * Quaternion.Inverse(hipRest);
            var pose = UpperBodyAimPose.Solve(settings, hipTurn, state.FireWeight, state.ReloadWeight, driver.LookPitch, applied);
            for (var i = 0; i < bones.Length; i++)
            {
                clipPose[i] = bones[i].localRotation;
            }

            for (var i = 0; i < SpineCount; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Twist, settings.twistShare[i]), root, toRoot);
            }

            for (var i = 0; i < SpineCount; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Pitch, settings.pitchShare[i]), root, toRoot);
            }

            for (var i = SpineCount; i < bones.Length; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Neck, 1f / (bones.Length - SpineCount)), root, toRoot);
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
