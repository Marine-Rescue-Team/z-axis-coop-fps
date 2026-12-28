using System.Linq;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 3인칭 몸의 상체와 총을 보는 방향으로 돌리고, 하체가 상체와 따로 놀지 않게 골반과 다리를 함께 맞춘다(#300).
    /// 애니메이터가 자세를 쓴 뒤(LateUpdate) 뼈를 돌린다. 계산은 UpperBodyAimPose.
    /// <list type="bullet">
    /// <item>상체 좌우: 옆걸음 클립은 골반을 틀고 척추로 되돌려 정면을 보는데, 쏘기·재장전·호령 층이 그 척추를 덮어 상체가 골반을 따라 돈다.
    /// 세 층의 무게만큼 골반이 실제로 돈 회전을 되돌린다. 층이 없으면(걷기만 하면) 가슴의 방향은 클립 그대로다.</item>
    /// <item>하체: 옆걸음 클립은 골반과 다리가 통째로 옆을 향해 허리가 꺾여 보인다. 걷기만 할 때도 골반을 보는 쪽으로 되돌리고(hipShare),
    /// 발목은 클립의 자리에 둔 채 무릎과 발끝을 그 일부만 따라 돌린다. 멀어서 닿지 않는 발은 끌려온다.</item>
    /// <item>두 팔: 왼쪽으로 걸으며 쏠 때는 총구를 맞추는 각도가 허리의 비틀림에 더해지므로 상체 대신 두 팔이 총과 함께 돈다.</item>
    /// <item>위아래: 보는 각도(CharacterAnimationDriver.LookPitch)만큼 기울인다. 호령 층의 무게만큼은 뺀다.</item>
    /// <item>돌진 중에는 뺀다. 애니메이터가 꺼진 동안(쓰러짐의 래그돌)은 뼈를 건드리지 않고, 다시 켜지면 0에서 들어온다.</item>
    /// <item>쓰러지는 순간에는 숙인 각도를 MaxDownedPitch까지만 남긴다. 깊이 숙인 채 래그돌이 되면 두 다리와 머리·손으로 버티고 선 채 굳는다.
    /// 래그돌은 Downed에서 자세를 가져가므로, 그보다 늘 먼저 오는 Damaged(이미 쓰러진 상태)에서 고친다.</item>
    /// </list>
    /// CharacterAnimationDriver가 켜질 때 붙인다(그래픽이 없는 서버에는 붙이지 않는다). 엠버 뼈를 찾지 못하면 아무 일도 하지 않는다.
    /// 다른 LateUpdate가 모두 보정된 자세를 읽도록 먼저 돈다. 복제 엠버는 LateUpdate에서 받은 값으로 쓰러지기도 하는데, 그때도 보이던 자세에서 무너진다.
    /// Update에서 총구와 탄창 자리를 읽는 쪽(총구 효과, 떨어지는 탄창)은 앞 프레임에 화면에 나온, 보정된 자세를 읽는다.
    /// 몸 모델의 뼈만 옮기므로 판정(캡슐, HeadHitbox)과 1인칭 팔, 사격 레이는 바뀌지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class UpperBodyAim : MonoBehaviour
    {
        private const int Hip = 0;
        private const int FirstThigh = 1;
        private const int FirstCalf = 3;
        private const int FirstFoot = 5;
        private const int FirstSpine = 7;
        private const int FirstNeck = 10;
        private const int LeftUpperArm = 13;
        private const int RightUpperArm = 14;
        private const int RightForearm = 15;
        private const int RightHand = 16;

        // 도. 쓰러지는 순간 남기는 숙임. 45°까지는 저절로 눕고 50°부터 선 채로 굳는 일이 있어(#300에서 잼) 여유를 두었다.
        private const float MaxDownedPitch = 30f;

        // 부모에서 자식 순서. 골반, 두 다리(허벅지, 종아리, 발), 척추 셋, 목과 머리 셋, 두 팔이다.
        private static readonly string[] BoneNames =
        {
            "CC_Base_Hip", "CC_Base_L_Thigh", "CC_Base_R_Thigh", "CC_Base_L_Calf", "CC_Base_R_Calf", "CC_Base_L_Foot", "CC_Base_R_Foot",
            "CC_Base_Waist", "CC_Base_Spine01", "CC_Base_Spine02",
            "CC_Base_NeckTwist01", "CC_Base_NeckTwist02", "CC_Base_Head",
            "CC_Base_L_Upperarm", "CC_Base_R_Upperarm", "CC_Base_R_Forearm", "CC_Base_R_Hand",
        };

        private CharacterAnimationDriver driver;
        private Quaternion hipRest;
        private Transform[] bones;
        private Quaternion[] clipPose;
        private Quaternion[] writtenPose;
        private bool written;

        // 골반은 자리도 옮긴다.
        private Vector3 clipHipPosition;
        private Vector3 writtenHipPosition;

        // 걷는 방향을 급히 바꿔도 상체가 튀지 않게 시간으로 따라가는 값. 두 팔이 총구를 맞추는 몫과, 골반을 옮긴 거리(뿌리 기준)다.
        private float armShare;
        private Vector3 hipOffset;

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

            RestoreUntouched();
            Write(writtenFire, writtenReload, writtenHornCall, MaxDownedPitch / writtenWeight, writtenWeight, 0f);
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

            if (written)
            {
                RestoreUntouched();
            }

            written = Weight > 0f;
            if (written)
            {
                Write(state.FireWeight, state.ReloadWeight, state.HornCallWeight, driver.LookPitch * (1f - state.HornCallWeight), Weight, dt);
            }
        }

        // 지금 뼈의 자세(클립)를 기억하고 그 위에 보정을 쓴다.
        private void Write(float fire, float reload, float hornCall, float pitch, float weight, float dt)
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
            // 보정이 들어오고 빠지는 동안에는 weight가 부드럽게 하므로 바로 따라간다.
            var step = weight < 1f ? float.PositiveInfinity : dt;
            var share = UpperBodyAimPose.ArmShare(settings, hipTurn);
            armShare = settings.armAimTime > 0f ? Mathf.MoveTowards(armShare, share, step / settings.armAimTime) : share;
            var pose = UpperBodyAimPose.Solve(settings, hipTurn, fire, reload, hornCall, pitch, armShare, weight);
            for (var i = 0; i < bones.Length; i++)
            {
                clipPose[i] = bones[i].localRotation;
            }

            clipHipPosition = bones[Hip].localPosition;
            TurnHipAndLegs(settings, pose.Hip, step * settings.hipMoveSpeed, root, toRoot);

            for (var i = FirstSpine; i < FirstNeck; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.SpineTwist, settings.twistShare[i - FirstSpine]), root, toRoot);
            }

            for (var i = FirstSpine; i < FirstNeck; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Pitch, settings.pitchShare[i - FirstSpine]), root, toRoot);
            }

            for (var i = FirstNeck; i < LeftUpperArm; i++)
            {
                Turn(bones[i], UpperBodyAimPose.Share(pose.Neck, 1f / (LeftUpperArm - FirstNeck)), root, toRoot);
            }

            TurnArms(pose.Pitch * pose.Arms * Quaternion.Inverse(pose.Pitch), root, toRoot);
            writtenHipPosition = bones[Hip].localPosition;

            for (var i = 0; i < bones.Length; i++)
            {
                writtenPose[i] = bones[i].localRotation;
            }
        }

        // 골반을 돌리고 다리를 맞춘다. 발목은 클립의 자리에 두고, 무릎과 발끝은 골반이 돈 각도의 일부만 따라온다.
        // 골반은 두 고관절의 가운데를 축으로 돌아 고관절이 발 위에 남는다.
        private void TurnHipAndLegs(in UpperBodyAimSettings settings, Quaternion turn, float maxMove, Quaternion root, Quaternion toRoot)
        {
            var hip = bones[Hip];
            var ankles = (bones[FirstFoot].position, bones[FirstFoot + 1].position);
            var feet = (bones[FirstFoot].rotation, bones[FirstFoot + 1].rotation);
            var middle = (bones[FirstThigh].position + bones[FirstThigh + 1].position) * 0.5f;
            var arm = hip.position - middle;
            var moved = root * turn * toRoot * arm - arm;
            moved = Vector3.ProjectOnPlane(moved, root * Vector3.up);
            moved -= root * Vector3.up * (settings.hipDrop * Mathf.Sin(Quaternion.Angle(Quaternion.identity, turn) * Mathf.Deg2Rad));
            Turn(hip, turn, root, toRoot);
            hipOffset = Vector3.MoveTowards(hipOffset, toRoot * moved, maxMove);
            hip.position += root * hipOffset;
            var knee = Quaternion.Inverse(turn) * UpperBodyAimPose.Share(turn, settings.kneeFollow);
            for (var side = 0; side < 2; side++)
            {
                Turn(bones[FirstThigh + side], knee, root, toRoot);
                Reach(bones[FirstThigh + side], bones[FirstCalf + side], bones[FirstFoot + side], side == 0 ? ankles.Item1 : ankles.Item2);
                bones[FirstFoot + side].rotation = root * UpperBodyAimPose.Share(turn, settings.footFollow) * toRoot * (side == 0 ? feet.Item1 : feet.Item2);
            }
        }

        // 두 팔과 총을 왼쪽 어깨를 축으로 함께 돌린다. 왼팔은 거의 펴져 있어 통째로 돌고, 굽어 있는 오른팔이 총을 쥔 자리를 따라간다.
        private void TurnArms(Quaternion turn, Quaternion root, Quaternion toRoot)
        {
            if (Quaternion.Angle(turn, Quaternion.identity) < 0.01f)
            {
                return;
            }

            var pivot = bones[LeftUpperArm].position;
            var world = root * turn * toRoot;
            var hand = bones[RightHand];
            var handPosition = pivot + world * (hand.position - pivot);
            var handRotation = world * hand.rotation;
            Turn(bones[LeftUpperArm], turn, root, toRoot);
            Turn(bones[RightUpperArm], turn, root, toRoot);
            Reach(bones[RightUpperArm], bones[RightForearm], hand, handPosition);
            hand.rotation = handRotation;
        }

        // 두 마디(허벅지와 종아리, 위팔과 아래팔)를 굽히고 돌려 끝을 target에 놓는다. 굽히는 방향은 지금 방향을 따른다. 멀면 다 펴기 전에 부드럽게 멈춘다.
        private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target)
        {
            var start = upper.position;
            var toEnd = end.position - start;
            var toMiddle = lower.position - start;
            var upperLength = toMiddle.magnitude;
            var lowerLength = (end.position - lower.position).magnitude;
            var full = (upperLength + lowerLength) * 0.995f;
            var soft = full * 0.04f;
            var distance = Mathf.Max((target - start).magnitude, Mathf.Abs(upperLength - lowerLength) * 1.01f);
            if (distance > full - soft)
            {
                distance = full - soft * Mathf.Exp(-(distance - full + soft) / soft);
            }

            var axis = Vector3.Cross(toEnd, toMiddle).normalized;
            var atStart = CornerAngle(upperLength, distance, lowerLength) - Vector3.Angle(toEnd, toMiddle);
            var atMiddle = CornerAngle(upperLength, lowerLength, distance) - Vector3.Angle(-toMiddle, end.position - lower.position);
            upper.rotation = Quaternion.AngleAxis(atStart, axis) * upper.rotation;
            lower.rotation = Quaternion.AngleAxis(atMiddle, axis) * lower.rotation;
            upper.rotation = Quaternion.FromToRotation(end.position - start, target - start) * upper.rotation;
        }

        // 세 변의 길이에서 a와 b 사이의 각, 도.
        private static float CornerAngle(float a, float b, float opposite)
        {
            return Mathf.Acos(Mathf.Clamp((a * a + b * b - opposite * opposite) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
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
                if (!bones[i].localRotation.Equals(writtenPose[i]))
                {
                    return false;
                }
            }

            return true;
        }

        // 애니메이터가 이번 프레임에 다시 쓰지 않은 뼈(클립에 곡선이 없는 뼈)와 골반의 자리를 보정하기 전으로 되돌린다. 그 위에 또 돌리면 쌓인다.
        private void RestoreUntouched()
        {
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i].localRotation.Equals(writtenPose[i]))
                {
                    bones[i].localRotation = clipPose[i];
                }
            }

            if (bones[Hip].localPosition.Equals(writtenHipPosition))
            {
                bones[Hip].localPosition = clipHipPosition;
            }
        }

        private static void Turn(Transform bone, Quaternion turn, Quaternion root, Quaternion toRoot)
        {
            bone.rotation = root * turn * toRoot * bone.rotation;
        }
    }
}
