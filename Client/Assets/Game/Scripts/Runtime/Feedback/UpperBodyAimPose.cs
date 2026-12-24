using System;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>상체 조준 보정(UpperBodyAim)의 수치. 기본값은 엠버 클립에 맞춘 것이다.</summary>
    [Serializable]
    public struct UpperBodyAimSettings
    {
        [Tooltip("도. 쏘기·재장전 자세(상체 클립)를 만들 때 골반이 향한 각도(오른쪽이 양수). 골반이 이 각도일 때 상체 클립이 만든 그대로 보인다.")]
        public float stanceHipYaw;

        [Tooltip("도. 쏘기 자세에서 총구가 정면에서 벗어난 각도(오른쪽이 양수). 쏠 때 상체를 이만큼 더 돌려 총구를 정면에 맞춘다. 머리는 돌리지 않는다. 재장전은 총을 기울이는 동작이라 맞추지 않는다.")]
        public float stanceGunYaw;

        [Tooltip("도. 위를 볼 때 척추가 젖혀지는 한도. 이보다 큰 각도는 여기로 부드럽게 줄어든다.")]
        [Range(1f, 89f)] public float maxSpineUp;

        [Tooltip("도. 아래를 볼 때 척추가 숙여지는 한도. 이보다 큰 각도는 여기로 부드럽게 줄어든다.")]
        [Range(1f, 89f)] public float maxSpineDown;

        [Tooltip("도. 척추가 못 따라간 위아래 각도를 목과 머리가 더 돌리는 한도.")]
        [Range(0f, 60f)] public float maxNeck;

        [Tooltip("골반이 튼 좌우 각도를 되돌릴 때 골반이 직접 돌아 맡는 비율. 다리는 걷는 방향 그대로 둔다. 나머지를 척추가 맡는다. 0이면 척추만 돈다.")]
        [Range(0f, 1f)] public float hipShare;

        [Tooltip("도. 호령 때 가슴을 다 되돌리지 않고 걷는 쪽으로 남기는 각도. 머리는 앞을 본다. 골반이 많이 튼 때만 남긴다(아래 두 각도).")]
        [Range(0f, 45f)] public float hornCallChestYaw;

        [Tooltip("도. 골반이 튼 각도가 이보다 작으면 호령 때 가슴을 다 되돌린다(제자리, 앞걸음).")]
        [Range(0f, 90f)] public float hornCallChestFrom;

        [Tooltip("도. 골반이 튼 각도가 이보다 크면 호령 때 가슴을 hornCallChestYaw만큼 남긴다. 사이에서는 부드럽게 늘어난다.")]
        [Range(0f, 90f)] public float hornCallChestFull;

        [Tooltip("골반이 맡고 남은 각도를 척추 세 마디(허리, 가운데, 가슴)가 나눠 갖는 비율. 합이 1이어야 한다.")]
        public Vector3 twistShare;

        [Tooltip("위아래로 기울일 때 척추 세 마디(허리, 가운데, 가슴)가 나눠 갖는 비율. 합이 1이어야 한다.")]
        public Vector3 pitchShare;

        [Tooltip("돌진이 시작될 때 보정이 빠지는 시간, 초.")]
        [Min(0f)] public float blendOutTime;

        [Tooltip("돌진이 끝나거나 되살아난 뒤 보정이 들어오는 시간, 초.")]
        [Min(0f)] public float blendInTime;

        public static UpperBodyAimSettings Default => new UpperBodyAimSettings
        {
            // Ember_IdleFire에서 잰 값. Ember_Reload의 처음과 끝, 서기 클립의 골반도 같다.
            stanceHipYaw = 5f,
            stanceGunYaw = -16f,
            maxSpineUp = 50f,
            maxSpineDown = 55f,
            maxNeck = 25f,
            hipShare = 0.4f,
            hornCallChestYaw = 15f,
            hornCallChestFrom = 20f,
            hornCallChestFull = 60f,
            twistShare = new Vector3(0.4f, 0.4f, 0.2f),
            pitchShare = new Vector3(0.3f, 0.35f, 0.35f),
            blendOutTime = 0.08f,
            blendInTime = 0.2f,
        };
    }

    /// <summary>
    /// 상체 조준 보정의 계산. 유니티 오브젝트를 보지 않는다. 모든 회전은 몸 모델의 뿌리 기준(x 오른쪽, y 위, z 정면)이고,
    /// 뼈의 뿌리 기준 회전 앞에 곱하는 값이다.
    /// </summary>
    public readonly struct UpperBodyAimPose
    {
        /// <summary>골반이 맡는 회전(수직축). 다리는 따라 돌지 않게 되돌린다.</summary>
        public readonly Quaternion Hip;

        /// <summary>골반이 튼 만큼 되돌리고, 쏠 때는 총구를 정면에 맞추는 회전. 골반의 몫(Hip)까지 더한 가슴의 회전이다.</summary>
        public readonly Quaternion Twist;

        /// <summary>Twist에서 골반의 몫을 뺀, 척추 세 마디가 나눠 갖는 회전.</summary>
        public Quaternion SpineTwist => Twist * Quaternion.Inverse(Hip);

        /// <summary>보는 각도로 기울이는 회전(척추 전체의 합). SpineTwist 다음에 곱한다.</summary>
        public readonly Quaternion Pitch;

        /// <summary>척추가 돈 뒤 목과 머리가 더 도는 회전. 총을 맞추려고 더 돌리거나 호령 때 남긴 좌우를 되돌리고 남은 위아래 각도를 채운다.</summary>
        public readonly Quaternion Neck;

        private UpperBodyAimPose(Quaternion hip, Quaternion twist, Quaternion pitch, Quaternion neck)
        {
            Hip = hip;
            Twist = twist;
            Pitch = pitch;
            Neck = neck;
        }

        /// <param name="hipTurn">골반이 기본 자세에서 돈 회전(뿌리 기준).</param>
        /// <param name="fireWeight">쏘기 층의 무게, 0~1.</param>
        /// <param name="reloadWeight">재장전 층의 무게, 0~1. 쏘기 층 위에 얹힌다.</param>
        /// <param name="hornCallWeight">호령 층의 무게, 0~1. 두 층 위에 얹힌다. 골반이 돈 좌우만 되돌려 제자리에서 쓸 때의 자세를 지키고, 많이 돌았으면 가슴을 조금 남긴다. 세 무게가 0이면 좌우는 클립 그대로다.</param>
        /// <param name="lookPitch">보는 위아래 각도, 도(아래가 양수. PlayerLook.Pitch와 같다).</param>
        /// <param name="weight">보정 전체의 정도, 0~1.</param>
        public static UpperBodyAimPose Solve(in UpperBodyAimSettings settings, Quaternion hipTurn, float fireWeight,
            float reloadWeight, float hornCallWeight, float lookPitch, float weight)
        {
            weight = Mathf.Clamp01(weight);
            hornCallWeight = Mathf.Clamp01(hornCallWeight);
            var firing = Mathf.Clamp01(fireWeight) * (1f - Mathf.Clamp01(reloadWeight));
            var covered = firing + Mathf.Clamp01(reloadWeight);
            var untwist = Quaternion.AngleAxis(settings.stanceHipYaw, Vector3.up) * Quaternion.Inverse(hipTurn);
            var hipForward = hipTurn * Vector3.forward;
            var hipYaw = Mathf.Atan2(hipForward.x, hipForward.z) * Mathf.Rad2Deg;
            var untwistYaw = settings.stanceHipYaw - hipYaw;
            var hornCall = Quaternion.AngleAxis(untwistYaw, Vector3.up);
            // 애니메이터가 층을 얹는 것과 같은 순서로 섞는다. 그래야 층이 들어오고 빠지는 동안 보정도 함께 넘어간다.
            var head = Quaternion.Slerp(Quaternion.identity, untwist, covered);
            head = Quaternion.Slerp(head, hornCall, hornCallWeight);
            head = Quaternion.Slerp(Quaternion.identity, head, weight);
            firing *= 1f - hornCallWeight;
            var chestYaw = -settings.stanceGunYaw * firing - HornCallChestYaw(settings, untwistYaw) * hornCallWeight;
            var twist = Quaternion.AngleAxis(chestYaw * weight, Vector3.up) * head;
            var hip = Quaternion.AngleAxis(settings.hipShare * untwistYaw * Mathf.Lerp(covered, 1f, hornCallWeight) * weight, Vector3.up);

            var look = lookPitch * weight;
            var spine = SpinePitch(settings, look);
            var neck = Mathf.Clamp(look - spine, -settings.maxNeck, settings.maxNeck);
            var pitch = Quaternion.AngleAxis(spine, Vector3.right);
            var headPitch = Quaternion.AngleAxis(spine + neck, Vector3.right);
            return new UpperBodyAimPose(hip, twist, pitch, headPitch * head * Quaternion.Inverse(pitch * twist));
        }

        /// <summary>호령 때 가슴이 덜 되돌아가는 각도, 도(부호는 untwistYaw와 같다). 골반이 많이 튼 때만 부드럽게 늘어난다.</summary>
        private static float HornCallChestYaw(in UpperBodyAimSettings settings, float untwistYaw)
        {
            var amount = Mathf.InverseLerp(settings.hornCallChestFrom, settings.hornCallChestFull, Mathf.Abs(untwistYaw));
            return Mathf.Sign(untwistYaw) * settings.hornCallChestYaw * Mathf.SmoothStep(0f, 1f, amount);
        }

        /// <summary>척추가 기우는 각도, 도. 한도의 2/3까지는 보는 각도 그대로이고, 그 뒤 한도까지 꺾임 없이 줄어든다.</summary>
        public static float SpinePitch(in UpperBodyAimSettings settings, float lookPitch)
        {
            var limit = lookPitch < 0f ? settings.maxSpineUp : settings.maxSpineDown;
            var straight = limit * 2f / 3f;
            var angle = Mathf.Abs(lookPitch);
            if (angle > straight)
            {
                var room = limit - straight;
                angle = straight + room * (1f - Mathf.Exp(-(angle - straight) / room));
            }

            return Mathf.Sign(lookPitch) * angle;
        }

        /// <summary>전체 회전 중 한 마디의 몫. 몫의 합이 1이면 이어 곱해 전체 회전이 된다(같은 축이라 순서와 상관없다).</summary>
        public static Quaternion Share(Quaternion total, float share)
        {
            return Quaternion.Slerp(Quaternion.identity, total, share);
        }
    }
}
