using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 유닛을 정한 시간 동안 정한 수평 변위만큼 밀어낸다. 편(Team)과 상관없이 누구든 부를 수 있다(폭발 넉백, 돌진 밀어내기 등).
    /// 밀 유닛에 연결된 오브젝트(UnitLink)에 이 컴포넌트를 붙이고, 같은 오브젝트의 UnitMotorDriver에 매 스텝 나눠 넣는다.
    /// <para>
    /// 시간: Update(Time.deltaTime)로 흐른다. 실행 순서는 -5로, EmberKitDriver(-10)보다 늦고 UnitMotorDriver(0)보다 먼저 돈다.
    /// 대상에 이 컴포넌트가 이미 붙어 있으면, -5보다 먼저 도는 호출자가 Apply한 밀어내기는 같은 프레임의 Step에서 첫 조각이 들어간다.
    /// 이번 Apply에서 새로 붙었으면 Unity가 그 프레임에 새 컴포넌트의 Update를 부른다는 것을 보장하지 않아 첫 조각이 다음 프레임일 수 있다.
    /// 지속 시간이 0이면 다음 Step에 한 번에 넘긴다.
    /// </para>
    /// <para>
    /// 정리: 유닛이 쓰러지거나(Downed) 되살아나거나(Revived) 제거되거나(Removed), 오브젝트의 연결이 풀리면(UnitLink.Unbound)
    /// 그 즉시 남은 밀어내기와 구독을 버린다. 이 컴포넌트가 꺼지거나 파괴될 때, Step에서 모터가 꺼져 있거나 유닛이 바뀌었을 때도 같다.
    /// 이동 드라이버가 아직 소비하지 않은 한 스텝분은 남을 수 있다.
    /// </para>
    /// <para>
    /// 막힘 알림(선택, #127): Apply에 blocked를 넘긴 밀어내기만, 매 Step 그 조각을 모터에 넣기 전에 대상의 CharacterController 캡슐로
    /// 조각 방향을 살핀다(조각 길이 + 접촉 여유). 유닛이 아닌 콜라이더(벽, 상자 등)의 가파른 면에 닿으면 막힌 것으로 보고,
    /// 그 조각은 넣되(벽 앞에서 멈추는 것은 컨트롤러의 충돌이 한다) 그 밀어내기의 남은 몫은 버리고 blocked를 그 콜라이더로 한 번 부른다.
    /// 유닛(UnitLink가 달린 몸: 다른 적, 아군, 엠버), 트리거, 꺼진 콜라이더, 처음부터 겹친 콜라이더, 바닥·걸을 수 있는 경사·천장,
    /// 발에서 stepOffset 높이 안의 턱(UnitMotorDriver의 벽 기준과 같다)은 막힘이 아니다.
    /// 알림은 모든 밀어내기를 처리한 뒤에 부른다(알림 안에서 대상이 쓰러져 정리돼도 반복이 깨지지 않게).
    /// blocked를 넘기지 않은 밀어내기(폭발 넉백 등)는 살피지 않고 이전과 똑같이 민다.
    /// </para>
    /// <para>
    /// 앞에서부터 밀기(선택, #127 뿔 들이받기의 끝 밀림): ApplyFrontFirst로 넣은 밀어내기만 따로 다룬다. 같은 쪽으로 함께 밀리는
    /// 줄 선 유닛들은 이동 드라이버의 실행 순서가 정해져 있지 않아, 뒤 유닛이 먼저 움직이면 아직 안 움직인 앞 유닛에 막혀 그 프레임의
    /// 조각을 잃는다. 그래서 이 밀어내기는 모터에 쌓아 두지 않고, 프레임마다 한 번(그 프레임에 처음 도는 Knockback의 Update에서)
    /// 모든 대상을 넘겨받은 앞 방향(forward)으로 앞에 있는 것부터 늘어놓아 UnitMotorDriver.MoveNow로 바로 옮긴다(StepFrontFirst).
    /// 조각 크기, 막힘 살핌과 알림, 정리는 보통 밀어내기와 같다. Apply로 넣은 밀어내기는 이 경로를 타지 않아 전과 똑같다.
    /// </para>
    /// <para>
    /// 시작 알림(선택, #159 띄우기 전용, internal): begin을 넘긴 밀어내기는 첫 조각을 옮기기 직전에 begin(true)를 한 번 부른다.
    /// 첫 조각이 다음 프레임으로 밀려도(위의 "새로 붙었으면") 띄우기의 세로 움직임이 수평 움직임과 같은 프레임에 시작하게 한다.
    /// 첫 조각 전에 버려지면(정리) begin(false)를 한 번 부른다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-5)]
    public sealed class Knockback : MonoBehaviour
    {
        private struct Push
        {
            public Vector3 RemainingDisplacement;
            public float RemainingTime;

            // null이면 막힘을 살피지 않는다. 막은 콜라이더와 닿은 지점·면 법선(캐스트의 hit)을 받는다.
            public Action<RaycastHit> Blocked;

            // 앞에서부터 밀기(ApplyFrontFirst)인지와 그 앞 방향(길이 1, 수평).
            public bool FrontFirst;
            public Vector3 Forward;

            // 시작 알림(없으면 null)과, 이미 첫 조각을 옮겼는지.
            public Action<bool> Begin;
            public bool Begun;
        }

        // 앞에서부터 밀기가 남아 있는 Knockback들과, 이번 프레임에 옮길 순서(앞 위치가 큰 것부터).
        private static readonly List<Knockback> FrontFirstActive = new List<Knockback>();
        private static readonly List<(Knockback Knockback, float Front)> FrontFirstOrder =
            new List<(Knockback, float)>();
        private static int frontFirstFrame = -1;

        // 조각 길이와 컨트롤러의 접촉 여유(skinWidth)에 더해 앞을 더 살핀다, m. 상대 콜라이더의 접촉 여유(기본 0.01)보다 조금 넉넉하게 둔다.
        // 컨트롤러는 벽에서 skinWidth만큼 떨어져 멈추므로, 벽에 붙은 다음 조각에서 반드시 닿는다. ChargeSweep과 같은 값이다.
        private const float BlockProbeExtra = 0.05f;

        // 법선의 Y 절댓값이 이보다 작으면 벽으로 본다(UnitMotorDriver, ChargeWallRule과 같은 기준).
        private const float WallNormalMaxY = ChargeWallRule.WallNormalMaxY;

        private static readonly RaycastHit[] BlockHits = new RaycastHit[16];

        private readonly List<Push> pushes = new List<Push>();
        private readonly List<(Action<RaycastHit> Callback, RaycastHit Blocker)> blockedHits =
            new List<(Action<RaycastHit>, RaycastHit)>();
        private Unit unit;
        private UnitLink link;
        private UnitMotorDriver motor;
        private CharacterController controller;
        private bool frontFirstRegistered;

        /// <summary>
        /// 살아 있는 유닛을 duration초 동안 displacement(m)만큼 민다. displacement의 Y는 버린다. 밀기 시작하면 true.
        /// 다음이면 밀지 않고(구독도 남기지 않고) false: 유닛이 없거나 살아 있지 않음, 연결된 오브젝트(UnitLink)가 없거나 꺼져 있음,
        /// 그 오브젝트의 UnitMotorDriver가 없거나 꺼져 있음, 이미 붙은 Knockback이 꺼져 있음,
        /// 수평 변위의 제곱 길이가 0이거나 유한하지 않음, duration이 음수·NaN·무한대.
        /// 다른 PC가 옮기는 플레이어면(UnitMotorDriver.MovedRemotely) 여기서 밀지 않고 그 PC에 넘긴 뒤 true. 복제 유닛은 밀지 않고 false.
        /// 여러 번 부르면 각각의 밀어내기가 겹쳐 더해진다.
        /// </summary>
        public static bool Apply(Unit unit, Vector3 displacement, float duration)
        {
            return Apply(unit, displacement, duration, null);
        }

        /// <summary>
        /// 서버가 보낸 밀어내기(UnitMotorDriver.KnockedBack)를 이 PC가 옮기는 내 캐릭터의 복제 유닛에 적용한다(#195). 나머지는 Apply와 같다.
        /// </summary>
        public static bool ApplyReceived(Unit unit, Vector3 displacement, float duration)
        {
            return Apply(unit, displacement, duration, null, false, default, null, received: true);
        }

        /// <summary>
        /// Apply(unit, displacement, duration)과 같고, blocked가 null이 아니면 밀리는 동안 벽·상자에 막히는지 살핀다.
        /// 막히면 그 밀어내기를 끝내고 blocked를 막은 콜라이더로 한 번 부른다(클래스 설명의 막힘 알림). 끝까지 막히지 않거나,
        /// 도중에 정리되면(쓰러짐, 부활, 제거, 연결 해제 등) 부르지 않는다. 대상에 CharacterController가 없으면 살피지 않는다.
        /// </summary>
        public static bool Apply(Unit unit, Vector3 displacement, float duration, Action<Collider> blocked)
        {
            return Apply(unit, displacement, duration, WithCollider(blocked), false, default, null);
        }

        /// <summary>Apply(unit, displacement, duration, blocked)와 같고 시작 알림(클래스 설명)을 받는다. 띄우기(Launch)가 쓴다.</summary>
        internal static bool Apply(Unit unit, Vector3 displacement, float duration, Action<Collider> blocked,
            Action<bool> begin)
        {
            return Apply(unit, displacement, duration, WithCollider(blocked), false, default, begin);
        }

        /// <summary>
        /// 위와 같되 막힘 알림이 캐스트의 hit(막은 콜라이더, 닿은 지점, 면 법선)을 받는다(#170: 벽에 부딪힌 자리 표시).
        /// </summary>
        internal static bool ApplyWithHit(Unit unit, Vector3 displacement, float duration, Action<RaycastHit> blocked,
            Action<bool> begin)
        {
            return Apply(unit, displacement, duration, blocked, false, default, begin);
        }

        /// <summary>
        /// Apply(unit, displacement, duration, blocked)와 같되, 앞에서부터 밀기로 넣는다(클래스 설명). 같은 forward로 함께 넣은
        /// 유닛들은 프레임마다 forward 쪽으로 앞에 있는 것부터 옮겨져, 이동 순서와 상관없이 서로 막지 않고 같은 거리를 간다.
        /// forward의 Y는 버리고 길이 1로 맞춘다. 수평 길이가 0이거나 숫자가 아니면 displacement의 방향을 쓴다.
        /// </summary>
        public static bool ApplyFrontFirst(Unit unit, Vector3 displacement, float duration, Vector3 forward,
            Action<Collider> blocked)
        {
            return ApplyFrontFirst(unit, displacement, duration, forward, blocked, null);
        }

        /// <summary>ApplyFrontFirst와 같고 시작 알림(클래스 설명)을 받는다. 띄우기(Launch)가 쓴다.</summary>
        internal static bool ApplyFrontFirst(Unit unit, Vector3 displacement, float duration, Vector3 forward,
            Action<Collider> blocked, Action<bool> begin)
        {
            return ApplyFrontFirstWithHit(unit, displacement, duration, forward, WithCollider(blocked), begin);
        }

        /// <summary>
        /// ApplyFrontFirst와 같되 막힘 알림이 캐스트의 hit(막은 콜라이더, 닿은 지점, 면 법선)을 받는다(#170).
        /// </summary>
        internal static bool ApplyFrontFirstWithHit(Unit unit, Vector3 displacement, float duration, Vector3 forward,
            Action<RaycastHit> blocked, Action<bool> begin)
        {
            forward.y = 0f;
            var sqr = forward.sqrMagnitude;
            if (!(sqr > 1e-12f) || float.IsInfinity(sqr))
            {
                forward = new Vector3(displacement.x, 0f, displacement.z);
            }

            return Apply(unit, displacement, duration, blocked, true, forward.normalized, begin);
        }

        // 콜라이더만 받는 알림을 hit을 받는 알림으로 감싼다.
        private static Action<RaycastHit> WithCollider(Action<Collider> blocked)
        {
            return blocked != null ? hit => blocked(hit.collider) : (Action<RaycastHit>)null;
        }

        private static bool Apply(Unit unit, Vector3 displacement, float duration, Action<RaycastHit> blocked,
            bool frontFirst, Vector3 forward, Action<bool> begin, bool received = false)
        {
            if (unit == null || unit.IsRemoved || unit.State != UnitLifeState.Alive
                || !(duration >= 0f) || float.IsInfinity(duration))
            {
                return false;
            }

            displacement.y = 0f;
            // NaN·무한대 성분과, 성분은 유한해도 제곱 길이가 넘치는 큰 값을 함께 거른다.
            var sqr = displacement.sqrMagnitude;
            if (!(sqr > 0f) || float.IsInfinity(sqr))
            {
                return false;
            }

            if (!UnitLink.TryFind(unit, out var link) || !link.gameObject.activeInHierarchy
                || !link.TryGetComponent<UnitMotorDriver>(out var motor))
            {
                return false;
            }

            // 복제 유닛은 서버가 보낸 것(ApplyReceived)만 받는다. 이 PC가 스스로 판정한 것까지 받으면 두 번 밀린다.
            // 내 화면에서 먼저 옮겨 보이는 적(ChargeCarryPreview)은 표시라서 받는다.
            if (unit.IsReplica && !received && !motor.SteppedOutside)
            {
                return false;
            }

            if (motor.MovedRemotely)
            {
                motor.RaiseKnockedBack(displacement, duration);
                return true;
            }

            if (!motor.enabled)
            {
                return false;
            }

            if (link.TryGetComponent<Knockback>(out var knockback))
            {
                if (!knockback.enabled)
                {
                    return false;
                }
            }
            else
            {
                knockback = link.gameObject.AddComponent<Knockback>();
            }

            knockback.AddPush(unit, link, motor, displacement, duration, blocked, frontFirst, forward, begin);
            return true;
        }

        private void AddPush(Unit target, UnitLink targetLink, UnitMotorDriver targetMotor, Vector3 displacement,
            float duration, Action<RaycastHit> blocked, bool frontFirst, Vector3 forward, Action<bool> begin)
        {
            if (unit != target || link != targetLink)
            {
                ClearPushes();
                unit = target;
                link = targetLink;
                unit.Downed += OnUnitChanged;
                // 피해를 듣는 쪽이 즉시 부활시키면 Downed가 생략될 수 있다.
                unit.Revived += OnUnitChanged;
                unit.Removed += OnUnitChanged;
                // Unbind 뒤 같은 프레임에 같은 유닛을 다시 Bind해도 이전 밀어내기가 이어지지 않게 풀리는 즉시 버린다.
                link.Unbound += OnUnbound;
            }

            motor = targetMotor;
            controller = targetMotor.GetComponent<CharacterController>();
            pushes.Add(new Push
            {
                RemainingDisplacement = displacement, RemainingTime = duration, Blocked = blocked,
                FrontFirst = frontFirst, Forward = forward, Begin = begin
            });
            if (frontFirst && !frontFirstRegistered)
            {
                frontFirstRegistered = true;
                FrontFirstActive.Add(this);
            }
        }

        /// <summary>남은 밀어내기가 있는지.</summary>
        internal bool IsPushing => pushes.Count > 0;

        private void Update()
        {
            // 앞에서부터 밀기는 프레임마다 한 번, 처음 도는 Knockback이 모두를 순서대로 옮긴다.
            if (FrontFirstActive.Count > 0 && frontFirstFrame != Time.frameCount)
            {
                frontFirstFrame = Time.frameCount;
                StepFrontFirst(Time.deltaTime);
            }

            Step(Time.deltaTime);
        }

        /// <summary>
        /// 앞에서부터 밀기(ApplyFrontFirst)로 넣은 모든 밀어내기를 한 프레임 진행한다. 대상을 각자의 앞 방향으로 앞에 있는 것부터
        /// 늘어놓아 바로 옮긴다. Update가 프레임마다 한 번 부른다(EditMode 테스트에서 직접 부를 수 있게 internal).
        /// 바깥이 움직이는 대상(UnitMotorDriver.SteppedOutside)은 steppedOutside로 그 바깥이 부를 때만 옮긴다.
        /// </summary>
        internal static void StepFrontFirst(float deltaTime, bool steppedOutside = false)
        {
            FrontFirstOrder.Clear();
            for (var i = FrontFirstActive.Count - 1; i >= 0; i--)
            {
                var knockback = FrontFirstActive[i];
                if (knockback == null || !knockback.TryGetFront(out var front))
                {
                    FrontFirstActive.RemoveAt(i);
                    if (knockback != null)
                    {
                        knockback.frontFirstRegistered = false;
                    }

                    continue;
                }

                if ((knockback.motor != null && knockback.motor.SteppedOutside) == steppedOutside)
                {
                    FrontFirstOrder.Add((knockback, front));
                }
            }

            FrontFirstOrder.Sort((a, b) => b.Front.CompareTo(a.Front));

            // 알림 안에서 목록이 바뀌어도 되도록 복사해 돈다.
            var order = FrontFirstOrder.ToArray();
            FrontFirstOrder.Clear();
            foreach (var (knockback, _) in order)
            {
                if (knockback != null)
                {
                    knockback.StepPushes(deltaTime, true);
                }
            }
        }

        // 앞에서부터 밀기가 남아 있으면 그 앞 방향으로 잰 지금 위치(여럿이면 가장 큰 값)를 준다.
        private bool TryGetFront(out float front)
        {
            front = float.NegativeInfinity;
            var found = false;
            var position = transform.position;
            foreach (var push in pushes)
            {
                if (push.FrontFirst)
                {
                    front = Mathf.Max(front, Vector3.Dot(position, push.Forward));
                    found = true;
                }
            }

            return found;
        }

        private void OnDisable()
        {
            ClearPushes();
        }

        private void OnDestroy()
        {
            ClearPushes();
        }

        /// <summary>보통 밀어내기(Apply)를 한 프레임 진행한다. 앞에서부터 밀기는 StepFrontFirst가 한다.</summary>
        internal void Step(float deltaTime)
        {
            StepPushes(deltaTime, false);
        }

        // frontFirst가 false면 보통 밀어내기를 모터에 쌓고, true면 앞에서부터 밀기를 바로 옮긴다. 나머지는 같다.
        private void StepPushes(float deltaTime, bool frontFirst)
        {
            if (pushes.Count == 0)
            {
                return;
            }

            // 꺼진 모터에 쌓아 두면 켜질 때 한꺼번에 튀므로 버린다.
            if (link == null || link.Unit != unit || unit.IsRemoved || unit.State != UnitLifeState.Alive || motor == null
                || !motor.enabled)
            {
                ClearPushes();
                return;
            }

            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            for (var i = pushes.Count - 1; i >= 0; i--)
            {
                var push = pushes[i];
                if (push.FrontFirst != frontFirst)
                {
                    continue;
                }

                if (!push.Begun)
                {
                    push.Begun = true;
                    pushes[i] = push;
                    push.Begin?.Invoke(true);
                }

                var last = deltaTime >= push.RemainingTime;
                var displacement = last
                    ? push.RemainingDisplacement
                    : push.RemainingDisplacement * (deltaTime / push.RemainingTime);
                if (push.Blocked != null && TryFindBlocker(controller, displacement, out var blocker))
                {
                    // 막힌 조각도 넣는다. 벽 앞에서 멈추는 것은 컨트롤러의 충돌이 한다. 남은 몫은 버린다.
                    Move(displacement, frontFirst);
                    pushes.RemoveAt(i);
                    blockedHits.Add((push.Blocked, blocker));
                    continue;
                }

                Move(displacement, frontFirst);
                if (last)
                {
                    pushes.RemoveAt(i);
                    continue;
                }

                push.RemainingDisplacement -= displacement;
                push.RemainingTime -= deltaTime;
                pushes[i] = push;
            }

            if (pushes.Count == 0)
            {
                ClearPushes();
            }

            NotifyBlocked();
        }

        private void Move(Vector3 displacement, bool now)
        {
            if (now)
            {
                motor.MoveNow(displacement);
            }
            else
            {
                motor.AddDisplacement(displacement);
            }
        }

        // 모아 둔 막힘 알림을 부른다. 알림 안에서 새 밀어내기가 들어오거나 정리돼도 되도록 목록을 먼저 비운다.
        private void NotifyBlocked()
        {
            if (blockedHits.Count == 0)
            {
                return;
            }

            var hits = blockedHits.ToArray();
            blockedHits.Clear();
            foreach (var (callback, blocker) in hits)
            {
                callback(blocker);
            }
        }

        /// <summary>
        /// 컨트롤러 캡슐로 수평 이동 step 방향을 살펴(길이 + 접촉 여유), 막는 가장 가까운 콜라이더를 찾는다. 기준은 클래스 설명의 막힘 알림.
        /// blocker는 그 캐스트의 hit이다(collider가 막은 콜라이더, point·normal이 닿은 지점과 면 법선). 못 찾으면 default.
        /// 컨트롤러가 없거나 꺼져 있거나 수평 길이가 0이면 false. 뿔 들이받기의 끌고 가기(ChargeCarry)도 같은 기준으로 쓴다.
        /// stepAtContact가 true면(끌고 가기) 닿은 자리에서 턱인지도 본다(ChargeSweep.IsClimbableStep). 한 프레임 이동이 길어 몇 칸 앞의
        /// 계단 디딤판에 닿아도 그 앞 디딤판보다 stepOffset 이하로 높으면 막힌 것이 아니다. 밀어내기는 지금처럼 false로 쓴다.
        /// </summary>
        internal static bool TryFindBlocker(CharacterController controller, Vector3 step, out RaycastHit blocker,
            bool stepAtContact = false)
        {
            blocker = default;
            var found = false;
            step.y = 0f;
            var length = step.magnitude;
            if (controller == null || !controller.enabled || !(length > 1e-6f))
            {
                return false;
            }

            var controllerTransform = controller.transform;
            var scale = controllerTransform.lossyScale;
            var radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var height = Mathf.Max(controller.height * Mathf.Abs(scale.y), radius * 2f);
            var center = controllerTransform.TransformPoint(controller.center);
            var half = Vector3.up * (height * 0.5f - radius);
            var bottom = center.y - height * 0.5f;
            var stepOffset = controller.stepOffset * Mathf.Abs(scale.y);

            var count = Physics.CapsuleCastNonAlloc(center + half, center - half, radius, step / length, BlockHits,
                length + controller.skinWidth + BlockProbeExtra, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = BlockHits[i];
                BlockHits[i] = default;
                var hitCollider = hit.collider;

                // 처음부터 겹친 콜라이더는 법선이 이동 반대 방향, 점이 0으로 들어와 면을 알 수 없다.
                if (hitCollider == null || hitCollider == controller || !hitCollider.enabled
                    || hit.distance >= nearest
                    || (hit.distance <= 0f && hit.point == Vector3.zero)
                    || Mathf.Abs(hit.normal.normalized.y) >= WallNormalMaxY
                    || hit.point.y <= bottom + stepOffset
                    || hitCollider.GetComponentInParent<UnitLink>() != null
                    || (stepAtContact && ChargeSweep.IsClimbableStep(hit, controller, stepOffset)))
                {
                    continue;
                }

                nearest = hit.distance;
                blocker = hit;
                found = true;
            }

            return found;
        }

        private void OnUnitChanged(Unit changed)
        {
            if (ReferenceEquals(unit, changed))
            {
                ClearPushes();
            }
        }

        private void OnUnbound(UnitLink unbound)
        {
            if (ReferenceEquals(link, unbound))
            {
                ClearPushes();
            }
        }

        /// <summary>남은 밀어내기와 모든 구독을 버린다. OnDisable·OnDestroy가 부른다(EditMode 테스트에서 직접 부를 수 있게 internal).</summary>
        internal void ClearPushes()
        {
            if (unit != null)
            {
                unit.Downed -= OnUnitChanged;
                unit.Revived -= OnUnitChanged;
                unit.Removed -= OnUnitChanged;
            }

            if (link != null)
            {
                link.Unbound -= OnUnbound;
            }

            // 첫 조각 전에 버려지는 밀어내기의 시작 알림은 모두 정리한 뒤에 부른다.
            List<Action<bool>> unbegun = null;
            foreach (var push in pushes)
            {
                if (!push.Begun && push.Begin != null)
                {
                    (unbegun ??= new List<Action<bool>>()).Add(push.Begin);
                }
            }

            pushes.Clear();
            if (frontFirstRegistered)
            {
                frontFirstRegistered = false;
                FrontFirstActive.Remove(this);
            }

            unit = null;
            link = null;
            motor = null;
            controller = null;

            if (unbegun != null)
            {
                foreach (var begin in unbegun)
                {
                    begin(false);
                }
            }
        }
    }
}
