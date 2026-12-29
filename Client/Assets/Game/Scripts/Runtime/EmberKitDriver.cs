using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 엠버의 스킬(EmberKit)을 이동(UnitMotorDriver)에 잇는 얇은 연결부. 규칙은 EmberKit에 있다.
    /// 시간: 이 컴포넌트의 Update가 kit.Tick을 부르는 유일한 곳이다. 다른 곳에서 kit.Tick이나 Hero.Abilities.Tick을 부르지 않는다.
    /// 매 프레임 motor.SpeedMultiplier를 kit.EffectiveMoveSpeedMultiplier로, motor.JumpBlocked를 !kit.CanJump(돌진 중 점프 불가)로,
    /// motor.CrouchBlocked를 !kit.CanCrouch(돌진은 서서 한다, #98)로 맞추고,
    /// 일어설 수 있는지(kit.CanStand)는 motor.CanStand로 넣는다(앉아 있고 머리 위가 막힌 자리에서는 돌진이 나가지 않는다).
    /// 돌진 이동(kit.ChargeStep)은 AddSelfPropelledDisplacement(땅을 따라간다)로 넣는다.
    /// 돌진이 끌고 가는 적(kit.Carried)은 ChargeCarry가 엠버보다 먼저 옮긴다(이어 닿기와 막힘 알림 포함). 몸 반지름(kit.BodyRadius)은
    /// 엠버는 이 컴포넌트의 CharacterController, 적은 UnitLink로 찾은 오브젝트의 CharacterController에서 넣는다(ChargeCarry.Radius).
    /// 끌고 가기를 마친 뒤 돌진이 끝나 있으면 kit.FinishCarry로 적을 놓고 민다.
    /// 돌진이 끝나 민 적(kit.ChargePushed)은 공용 띄우기(Launch.ApplyFrontFirst, #159)로 PushDuration 동안 PushHeight만큼 띄워 민다.
    /// 오래 끌려온 적일수록 약하게 민다: 세기(kit.PushScaleOf)만큼 거리와 높이를, 세기의 제곱근만큼 시간을 줄인다(LaunchArc.Weakened).
    /// 수평 이동은 공용 Knockback이 나눠 민다(앞에서부터 밀기, Knockback.ApplyFrontFirst:
    /// 돌진 방향으로 앞에 있는 적부터 옮겨 줄 선 적들이 서로 막지 않는다. 대상의 오브젝트는 UnitLink로 찾고,
    /// 그 오브젝트에 UnitMotorDriver가 없으면 밀지 않는다). 살아 있는 대상만 밀고, 도중에 쓰러지거나 빠지면 남은 밀어내기를 Knockback이 버린다.
    /// 밀리던 적이 벽이나 상자에 막히면(Knockback의 막힘 알림) kit.TryPushBlocked에 막은 상자(DestructibleLink의 Destructible, 벽이면 null)를
    /// 넘긴다. 추가 피해, 기절, 상자 부수기는 EmberKit이 한다.
    /// 돌진 이동을 넣기 전에 ChargeSweep으로 앞을 살펴, 닿을 파괴 가능한 물체를 부수고(엠버는 닿은 자리에서 잠깐 멈췄다가 이어 간다, EmberKit.Breaker)
    /// 정면으로 막아선 벽이 있으면 돌진을 끝낸다(쓰러진 적은 UnitLink가 늘 판정에서 빼 두어 그대로 지나간다).
    /// 엠버에 CharacterController가 없으면 살피지 않는다.
    /// 벽에 부딪힌 자리(#170, ChargeWallHit): 돌진으로 몸이 벽에 부딪힐 때마다 그 유닛, 지점, 면 법선을 알린다. 표시(EmberKitFeedback)가 듣는다.
    /// motor.SpeedMultiplier, motor.JumpBlocked, motor.CrouchBlocked를 매 프레임 덮어쓴다. 다른 효과가 같은 값을 쓰려면 이 컴포넌트를 거쳐야 한다.
    /// 입력은 읽지 않는다(바깥이 UseSkill1/UseSkill2/UseUltimate를 부른다).
    /// 오브젝트 위치를 Unit.Position에 옮기는 일은 하지 않는다(판정은 Unit.Position으로 하므로 바깥이 맞춰야 한다).
    /// 이번 프레임에 넣은 이동이 같은 프레임에 반영되도록 UnitMotorDriver(기본 순서 0)보다 먼저 돈다.
    /// <para>
    /// 네트워크(#195, Mirror는 쓰지 않는다). 캐릭터를 조종하는 PC가 자기 캐릭터를 옮기고, 쓸 수 있는지와 효과는 서버가 정한다.
    /// <list type="number">
    /// <item>내 PC: 복제 유닛이면 Bind 대신 ApplyState로 서버의 상태를 받는다. UseSkill1/UseSkill2/UseUltimate는 받은 값으로 보아 쓸 수 있으면
    /// 번호를 붙인 요청을 보내고(Reported) 답을 기다리지 않고 시작한다(#298). 돌진은 바로 자기 캐릭터를 옮기며 앞을 살펴, 시작·상자·벽·끝을
    /// 보고한다(Reported). 그동안 끌고 가는 적은 내 화면에서 먼저 옮겨 보인다(ChargeCarryPreview). 호령과 폭주는 표시만 시작한다(ReplicaEmberKitView의 예측). 서버가 거절했으면 돌진은 그 자리에서 멈추고 표시는 받은 값으로 돌아간다.</item>
    /// <item>서버: 그 캐릭터의 UnitMotorDriver.MovedRemotely를 켜 두면 여기서 이동과 앞 살핌을 하지 않는다. 받은 요청과 보고는 ReceiveReport로 넘긴다.
    /// 적을 끌고 미는 것은 받은 위치로 지금과 같이 한다. 접속이 끊겨 MovedRemotely가 꺼지면 남은 돌진부터 여기서 한다.</item>
    /// <item>모든 클라: 한 번뿐인 표시(Happened)를 ApplyEvent로 받는다. 나머지는 상태에서 끌어낸다.</item>
    /// </list>
    /// </para>
    /// 연결이 풀리거나 이 컴포넌트가 꺼지면 끌고 가던 적을 밀지 않고 놓는다(kit.ReleaseCarry, 붙잡힘이 남지 않게).
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class EmberKitDriver : MonoBehaviour
    {
        public EmberKit Kit { get; private set; }

        /// <summary>표시 코드(EmberKitFeedback)가 보는 지금 Kit의 읽기 전용 상태. Kit이 없으면 null. Bind마다 새로 만들어진다(KitChanged 전에).</summary>
        public IEmberKitView View { get; private set; }

        /// <summary>
        /// Bind나 Unbind로 Kit이 바뀐 직후(Bind는 한 번만 올린다). 이미 연결이 없는데 Unbind하면 올리지 않는다.
        /// 표시(EmberKitFeedback)가 이걸 듣고 새 Kit에 붙는다.
        /// </summary>
        public event Action<EmberKitDriver> KitChanged;

        /// <summary>
        /// 돌진으로 몸이 벽에 부딪혔다(#170). (부딪힌 유닛, 지점(월드), 면 법선(벽에서 바깥쪽, 길이 1)). 실제로 벽에 닿은 몸마다 한 번이다.
        /// <list type="bullet">
        /// <item>엠버: 정면 벽에 막혀 돌진이 끝날 때(ChargeSweep, kit.TryStopAtWall이 true). 끌고 가던 정면의 적이 먼저 벽에 막혀
        /// 돌진이 끝난 경우에는 엠버가 벽에 닿지 않았으므로 올리지 않는다.</item>
        /// <item>끌려가던 적: 벽에 막힐 때(ChargeCarry, kit.TryCarryBlocked). 길이 막혀 함께 놓인 적은 그 적도 벽에 닿았을 때만.</item>
        /// <item>돌진 끝에 밀려 날아가던 적: 벽에 막힐 때(Knockback의 막힘 알림).</item>
        /// </list>
        /// 상자(파괴 가능한 물체)나 다른 유닛에 막힌 것은 올리지 않는다. 한 번의 돌진에 유닛마다 많아야 한 번이다
        /// (벽에 막힌 적은 놓여 더 끌려가지도 밀리지도 않고, 밀어내기는 막히면 끝난다. 추가 피해·기절과 같은 단위).
        /// 지점은 막힘 판정의 캐스트가 닿은 자리를 그 몸의 머리 높이(wallHitHeight)로 맞춘 것이다(ChargeWallContact). 규칙은 바꾸지 않는다.
        /// </summary>
        public event Action<Unit, Vector3, Vector3> ChargeWallHit;

        /// <summary>
        /// 내 PC가 서버에 보낼 스킬 요청과 돌진 보고(#195). 둘째 인자는 돌진이 닿은 상자(DestructibleLink)이고 그 밖에는 null이다.
        /// 일어난 순서대로 도착해야 한다. 서버는 같은 캐릭터의 ReceiveReport에 넘긴다. 복제 유닛의 내 캐릭터만 올린다.
        /// </summary>
        public event Action<SkillReport, Component> Reported;

        /// <summary>
        /// 서버가 모든 클라에 보낼 한 번뿐인 표시(#195). 둘째 인자는 밀린 적(UnitLink)이고 그 밖에는 null이다. 클라는 같은 캐릭터의
        /// ApplyEvent에 넘긴다. 진짜 유닛에 붙은 캐릭터만 올린다.
        /// </summary>
        public event Action<SkillEvent, Component> Happened;

        [Tooltip("벽에 부딪힌 자리(ChargeWallHit)의 높이: 부딪힌 몸(엠버든 적이든)의 발에서 그 캡슐 높이의 몇 배인지. 0은 발, 1은 머리 꼭대기. " +
                 "기본 0.89는 머리·뿔 높이(엠버 1.8m면 1.6m = 눈높이). 그 높이에 벽면이 없으면(낮은 담) 실제로 닿은 자리를 쓴다.")]
        [SerializeField, Range(0f, 1f)] private float wallHitHeight = 0.89f;

        private readonly ChargeSweep sweep = new ChargeSweep();
        private readonly ChargeCarry carry = new ChargeCarry();
        private UnitMotorDriver motor;
        private CharacterController controller;
        private Func<Unit, float> bodyRadius;
        private Func<bool> canStand;
        private Action<Unit, CharacterController, RaycastHit> wallHit;

        // 보고된 시작 자리와 닿은 상자·벽을 받아들이는 여유, m. 서버가 아는 위치는 그 PC에서 움직인 자리보다 동기화 지연만큼 늦다.
        private const float ReportSlack = 3f;

        // 복제 유닛일 때(ApplyState). 진짜 유닛이면 replica는 null이다.
        private readonly ReplicaCharge replicaCharge = new ReplicaCharge();
        private ReplicaEmberKitView replica;
        private Func<DestructibleLink, float, bool> hitCrate;
        private PlayerLocality locality;
        private UnitLink link;
        private ReplicaAbilitiesView replicaAbilities;
        private int lastRequest;
        private bool resumeCharge;
        private bool chargeEndPending;
        private ChargeCarryPreview carryPreview;

        // 진짜 유닛일 때, 끌고 가는 적을 마지막으로 옮겼을 때의 엠버 자리.
        private Vector3 carriedFrom;

        /// <param name="kit">엠버 스킬.</param>
        /// <param name="emberMotor">엠버의 이동.</param>
        public void Bind(EmberKit kit, UnitMotorDriver emberMotor)
        {
            // 이전 연결은 알리지 않고 풀고, 새 연결을 마친 뒤 한 번만 알린다.
            Release();
            Kit = kit ?? throw new ArgumentNullException(nameof(kit));
            View = new CoreEmberKitView(kit, this);
            motor = emberMotor ? emberMotor : throw new ArgumentNullException(nameof(emberMotor));
            controller = motor.GetComponent<CharacterController>();
            Kit.ChargePushed += OnChargePushed;
            bodyRadius ??= BodyRadiusOf;
            Kit.BodyRadius = bodyRadius;
            canStand ??= CanStand;
            Kit.CanStand = canStand;
            KitChanged?.Invoke(this);
        }

        /// <summary>
        /// 뿔 들이받기. 방향의 Y는 버린다. 쓰면 true. 앉아 있었으면 일어서서 돌진하고, 일어설 수 없는 자리면 쓰지 않는다(#98).
        /// 복제 유닛인 내 캐릭터면 받은 값으로 보아 쓸 수 있을 때 요청을 보내고 바로 돌진한다(#298).
        /// </summary>
        public bool UseSkill1(Vector3 direction)
        {
            if (Kit == null)
            {
                return TryPredictCharge(direction);
            }

            Kit.ChargeMovedRemotely = motor && motor.MovedRemotely;
            if (!Kit.TryCharge(direction.ToNumerics()))
            {
                return false;
            }

            // 이 프레임의 이동이 아직 남았으면 바로 일어서게 한다(다음 Step부터는 매 프레임 맞춘다).
            if (motor)
            {
                motor.CrouchBlocked = !Kit.CanCrouch;
            }

            return true;
        }

        /// <summary>방울 호령. 쓰면 true. 효과는 시전 시간이 지나면 걸린다. 복제 유닛인 내 캐릭터면 요청을 보내고 동작과 표시를 바로 시작한다.</summary>
        public bool UseSkill2()
        {
            return Use(AbilitySlot.Skill2, SkillAction.UseSkill2);
        }

        /// <summary>붉은 코 폭주. 게이지가 가득일 때만 쓰인다. 쓰면 true. 복제 유닛인 내 캐릭터면 요청을 보내고 바로 시작한다.</summary>
        public bool UseUltimate()
        {
            return Use(AbilitySlot.Ultimate, SkillAction.UseUltimate);
        }

        private bool Use(AbilitySlot slot, SkillAction request)
        {
            if (Kit != null)
            {
                return Kit.Hero.Abilities.TryUse(slot);
            }

            return TryPredict(slot, request);
        }

        private bool TryPredictCharge(Vector3 direction)
        {
            if (!CanStand() || !EmberKit.TryFlatten(direction.ToNumerics(), out var flat)
                || !TryPredict(AbilitySlot.Skill1, SkillAction.UseSkill1, flat.ToUnity()))
            {
                return false;
            }

            resumeCharge = false;
            replicaCharge.Start(flat, replica.Definition.Charge.Duration);
            Report(SkillAction.ChargeBegan, transform.position);
            if (motor)
            {
                motor.CrouchBlocked = true;
            }

            if (carryPreview == null)
            {
                carryPreview = gameObject.AddComponent<ChargeCarryPreview>();
            }

            carryPreview.Begin(Link, controller, replica, replicaCharge);
            return true;
        }

        // 받은 값으로 보아 쓸 수 있으면 요청을 보내고 내 화면에서는 쓴 것으로 친다. 쓸 수 없으면 혼자 하는 판처럼 아무 일도 하지 않는다.
        private bool TryPredict(AbilitySlot slot, SkillAction request, Vector3 direction = default)
        {
            if (replica == null || !isActiveAndEnabled || !IsMovedHere || !replicaAbilities.Get(slot).CanUse)
            {
                return false;
            }

            // 앞 돌진의 끝을 아직 알리지 않았으면 새 요청보다 먼저 알린다. 뒤에 가면 새 돌진을 끝낸다.
            ReportChargeEnd();
            replica.IsMovedHere = true;
            replica.Predict(slot, ++lastRequest);
            Report(request, direction, number: lastRequest);
            return true;
        }

        // ---- 네트워크(#195) ----

        /// <summary>
        /// 서버 쪽: 지금 Kit이 붙은 유닛의 번호(PlayerSnapshot.UnitSerial). EmberPlayer가 Bind할 때 정한다. 다른 유닛에 온 보고는 버린다.
        /// </summary>
        public int UnitSerial { get; set; }

        /// <summary>서버 쪽: 몇 번 요청까지 처리했는지(EmberKitSnapshot.SettledRequest). 유닛이 바뀌거나 접속이 끊겨도 이어진다.</summary>
        public int SettledRequest { get; private set; }

        /// <summary>
        /// 클라 쪽: 서버의 스킬 상태를 적용한다. 처음이거나 유닛 번호가 바뀌었으면 새 뷰를 만들고 KitChanged를 올린다. EmberPlayer.ApplySkills가 부른다.
        /// abilities는 그 유닛의 HUD 뷰이고, 쓸 수 있는지(게이지 포함)를 여기서 본다.
        /// </summary>
        public void ApplyState(EmberKitSnapshot state, EmberKitDefinition definition, UnitMotorDriver emberMotor,
            ReplicaAbilitiesView abilities)
        {
            if (replica != null && replica.State.UnitSerial == state.UnitSerial)
            {
                replica.Apply(state);
                return;
            }

            Release();
            motor = emberMotor;
            controller = motor.GetComponent<CharacterController>();
            replica = new ReplicaEmberKitView(state, definition, replicaCharge);
            View = replica;
            replicaAbilities = abilities;
            abilities.SetSkills(replica);

            // 다시 접속한 PC의 번호는 서버가 이미 처리한 번호 다음부터 매긴다. 그러지 않으면 첫 요청이 이미 처리된 것으로 보인다.
            lastRequest = Mathf.Max(lastRequest, state.SettledRequest);

            // 이미 돌진 중인 값을 처음 받았으면(다시 접속) 남은 만큼 이어서 옮긴다. 그 뒤의 돌진은 내가 쓴 것뿐이라 받은 값으로 시작하지 않는다.
            resumeCharge = state.Skill1.Active;
            KitChanged?.Invoke(this);
        }

        /// <summary>
        /// 서버 쪽: 캐릭터를 조종하는 PC의 요청이나 보고를 처리한다. 쓸 수 없는 요청과 맞지 않는 보고는 버린다.
        /// 판이 진행 중이 아니거나(이 컴포넌트가 꺼짐) 스킬이 없으면 아무 일도 하지 않는다. target은 닿은 상자의 서버 쪽 오브젝트다.
        /// </summary>
        public void ReceiveReport(SkillReport report, Component target)
        {
            // 거절하는 요청도 처리한 것으로 알려야 보낸 PC가 예측을 되돌린다.
            if (report.IsRequest)
            {
                SettledRequest = report.Number;
            }

            if (Kit == null || !isActiveAndEnabled || !report.IsFinite || report.UnitSerial != UnitSerial)
            {
                return;
            }

            // 이 보고와 함께 온 위치로 판정한다.
            Link?.SyncPosition();
            switch (report.Action)
            {
                case SkillAction.UseSkill1:
                    UseSkill1(report.Vector.ToUnity());
                    break;
                case SkillAction.UseSkill2:
                    UseSkill2();
                    break;
                case SkillAction.UseUltimate:
                    UseUltimate();
                    break;
                case SkillAction.ChargeBegan:
                    var here = Kit.Hero.Unit.Position;
                    Kit.BeginRemoteCharge(System.Numerics.Vector3.Distance(report.Vector, here) <= ReportSlack
                        ? report.Vector
                        : here);
                    break;
                case SkillAction.ChargeHitCrate:
                    var crate = target != null ? target.GetComponentInParent<DestructibleLink>() : null;
                    if (crate != null && crate.Destructible != null && IsOnChargePath(crate))
                    {
                        BreakReportedCrate(crate, report.Vector.ToUnity());
                    }

                    break;
                case SkillAction.ChargeHitWall:
                    if (Kit.ChargeMovedRemotely && Kit.IsChargeBegun && IsOnChargePath(report.Vector.ToUnity())
                        && Kit.TryStopAtWall(report.Normal))
                    {
                        RaiseWallHit(Kit.Hero.Unit, report.Vector.ToUnity(), report.Normal.ToUnity());
                        FinishRemoteCharge();
                    }

                    break;
                case SkillAction.ChargeEnded:
                    if (Kit.ChargeMovedRemotely && Kit.IsCharging)
                    {
                        Kit.EndRemoteCharge();
                        FinishRemoteCharge();
                    }

                    break;
            }
        }

        /// <summary>클라 쪽: 서버가 알린 한 번뿐인 표시를 보인다. target은 밀린 적의 이 PC 쪽 오브젝트다(없으면 보이지 않는다).</summary>
        public void ApplyEvent(SkillEvent skillEvent, Component target)
        {
            if (replica == null)
            {
                return;
            }

            if (skillEvent.Effect == SkillEffect.ChargePushed)
            {
                // 내 화면에서 먼저 민 적이면 그때 이미 보였다.
                if (target != null && (carryPreview == null || !carryPreview.OnServerPushed(target.GetComponent<UnitLink>())))
                {
                    replica.RaiseChargePushed(target.transform);
                }
            }
            else if (skillEvent.Effect == SkillEffect.EnemyHitWall || !IsMovedHere)
            {
                replica.RaiseChargeWallHit(skillEvent.Point.ToUnity(), skillEvent.Normal.ToUnity());
            }
        }

        // 서버가 허락한 돌진이 지나갈 길(시작점에서 돌진 거리까지)에 여유를 더한 안에 있는지. 돌진 중이 아니면 false.
        private bool IsOnChargePath(DestructibleLink crate)
        {
            foreach (var part in crate.GetComponentsInChildren<Collider>())
            {
                if (part.enabled && IsOnChargePath(part.bounds.ClosestPoint(ChargePathPointNear(part.bounds.center))))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsOnChargePath(Vector3 point)
        {
            return Kit.IsCharging && Kit.IsChargeBegun && Vector3.Distance(point, ChargePathPointNear(point)) <= ReportSlack;
        }

        private Vector3 ChargePathPointNear(Vector3 point)
        {
            var start = Kit.ChargeStart.ToUnity();
            var direction = Kit.ChargeDirection.ToUnity();
            var length = Kit.Definition.ChargeSpeed * Kit.Definition.Charge.Duration;
            return start + direction * Mathf.Clamp(Vector3.Dot(point - start, direction), 0f, length);
        }

        private void Report(SkillAction action, Vector3 vector = default, Vector3 normal = default, Component target = null,
            int number = 0)
        {
            Reported?.Invoke(new SkillReport(action, vector.ToNumerics(), normal.ToNumerics(), number,
                replica.State.UnitSerial), target);
        }

        // 돌진의 마지막 이동은 지난 프레임의 모터가 했다. 그 위치 다음에 끝을 알린다.
        private void ReportChargeEnd()
        {
            if (chargeEndPending)
            {
                chargeEndPending = false;
                Report(SkillAction.ChargeEnded);
            }
        }

        private UnitLink Link => link != null ? link : link = GetComponent<UnitLink>();

        // 이 PC가 이 캐릭터를 옮기는지.
        private bool IsMovedHere
        {
            get
            {
                if (locality == null)
                {
                    locality = GetComponent<PlayerLocality>();
                }

                return locality != null && locality.IsLocalPlayer;
            }
        }

        // 복제 유닛의 한 프레임. 받은 남은 시간을 줄이고, 내 캐릭터면 받은 배율을 이동에 넣고 돌진으로 옮긴다.
        private void StepReplica(float dt)
        {
            var movedHere = IsMovedHere && motor;
            replica.IsMovedHere = movedHere;
            if (movedHere)
            {
                MoveReplica(dt);
            }

            replica.Tick(dt);
        }

        private void MoveReplica(float dt)
        {
            ReportChargeEnd();
            var state = replica.State;
            var alive = Link != null && Link.Unit != null && Link.Unit.State == UnitLifeState.Alive;
            if (!alive)
            {
                replica.ClearPredictions();
                replicaCharge.Stop();
            }
            else if (Link.Unit.IsStunned || (!replica.IsWaiting(AbilitySlot.Skill1) && !state.Skill1.Active))
            {
                // 서버가 거절했거나, 끌려가던 적이 벽에 막혀 끝냈거나, 기절했다(#356). 그 자리에서 멈춘다.
                replicaCharge.Stop();
            }
            else if (resumeCharge)
            {
                replicaCharge.Start(state.ChargeDirection, state.Skill1.ActiveRemaining);
                Report(SkillAction.ChargeBegan, transform.position);
            }

            resumeCharge = false;

            replicaCharge.Tick(dt, replica.Definition, controller);
            hitCrate ??= HitCrate;
            sweep.BeforeMove(replicaCharge, controller, out var wallStop, hitCrate);
            if (wallStop.HasValue)
            {
                ChargeWallContact.Resolve(wallStop.Value, controller, wallHitHeight, out var point, out var normal);
                replica.RaiseChargeWallHit(point, normal);
                Report(SkillAction.ChargeHitWall, point, wallStop.Value.normal);
            }

            var charging = replicaCharge.IsCharging || replicaCharge.Moved;
            chargeEndPending = replicaCharge.Moved && !replicaCharge.IsCharging;
            motor.SpeedMultiplier = replicaCharge.IsCharging ? 0f : state.MoveSpeedMultiplier;
            motor.JumpBlocked = charging;
            motor.CrouchBlocked = charging;
            motor.AddSelfPropelledDisplacement(replicaCharge.ChargeStep.ToUnity());
        }

        // 돌진이 상자에 닿았다. 부수는 것은 서버이고, 여기서는 내 화면에서만 먼저 부수고(#200) 닿은 자리에서 잠깐 멈췄다가 지나간다.
        private bool HitCrate(DestructibleLink crate, float distance)
        {
            if (!replicaCharge.HitCrate(crate, distance, replica.Definition.ChargeCrateHitPause, controller))
            {
                return false;
            }

            crate.PredictBreak();
            Report(SkillAction.ChargeHitCrate, transform.position + replicaCharge.ChargeDirection.ToUnity() * distance, target: crate);
            return true;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행한다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float dt)
        {
            if (replica != null)
            {
                StepReplica(dt);
                return;
            }

            if (Kit == null)
            {
                return;
            }

            var movedRemotely = motor && motor.MovedRemotely;
            Kit.ChargeMovedRemotely = movedRemotely;
            Kit.Tick(dt);

            if (motor)
            {
                // 끌고 가는 적은 엠버의 앞 살핌보다 먼저 옮긴다. 엠버의 길에 선 적이 엠버보다 먼저 벽·상자에 닿으므로,
                // 그 적이 벽에 막히면 돌진이 여기서 끝나 아래 살핌이 그 너머의 벽·상자를 보지 않는다(상자면 부수고 이어 간다).
                MoveCarried(dt);
            }

            // 다른 PC가 옮기는 캐릭터면 앞 살핌과 이동은 그 PC가 하고 보고한다.
            if (motor && !movedRemotely)
            {
                // 옮기기 전에 살펴야 같은 프레임의 이동(UnitMotorDriver.Update)이 부서진 물체에 막히지 않는다.
                // 벽이면 돌진이 여기서 끝나므로, 속도 배율과 점프는 살핀 뒤의 상태로 맞춘다.
                sweep.BeforeMove(Kit, controller, out var wallStop);
                if (wallStop.HasValue)
                {
                    RaiseWallHit(Kit.Hero.Unit, controller, wallStop.Value);
                }

                motor.SpeedMultiplier = Kit.EffectiveMoveSpeedMultiplier;
                motor.JumpBlocked = !Kit.CanJump;
                motor.CrouchBlocked = !Kit.CanCrouch;
                // 돌진은 스스로 하는 이동이라 계단·내리막을 따라 땅에 붙어 내려간다(#109). 밀려나는 이동(Knockback)은 붙이지 않는다.
                motor.AddSelfPropelledDisplacement(Kit.ChargeStep.ToUnity());
            }

            // 이번 프레임에 돌진이 끝났으면(끝까지 감, 길이 막힘, 벽) 마지막 끌고 가기까지 마친 뒤 적을 놓고 민다.
            Kit?.FinishCarry();
        }

        private void MoveCarried(float dt)
        {
            wallHit ??= RaiseWallHit;
            carry.Step(Kit, controller, dt, wallHit, Kit.ChargeMovedRemotely ? carriedFrom : (Vector3?)null);
            carriedFrom = transform.position;
        }

        // 다른 PC가 옮기는 돌진이 contact에서 상자에 닿았다. 혼자 하는 판처럼, 끌고 가던 적이 앞에 있으면 그 적이 먼저 부딪힌다.
        private void BreakReportedCrate(DestructibleLink crate, Vector3 contact)
        {
            if (Kit.ChargeMovedRemotely && motor && Vector3.Distance(contact, transform.position) <= ReportSlack)
            {
                Kit.DetectLastChargeHits();
                MoveCarried(0f);
                carry.BreakByCarried(Kit, contact - transform.position, crate);
            }

            Kit.Breaker.TryBreak(crate.Destructible, 0f);
        }

        // 다른 PC가 옮긴 돌진이 보고로 끝났다. 끌던 적을 마지막 자리까지 함께 옮긴 뒤 놓고 민다.
        private void FinishRemoteCharge()
        {
            if (!Kit.IsCharging && motor)
            {
                MoveCarried(0f);
                Kit.FinishCarry();
            }
        }

        // 연결된 이동이 없으면 일어설 수 있다고 본다.
        private bool CanStand()
        {
            return !motor || motor.CanStand;
        }

        // 몸 반지름: 엠버는 이 연결의 컨트롤러, 적은 UnitLink로 찾은 오브젝트의 컨트롤러.
        private float BodyRadiusOf(Unit unit)
        {
            if (Kit != null && ReferenceEquals(unit, Kit.Hero.Unit))
            {
                return ChargeCarry.Radius(controller);
            }

            return ChargeCarry.RadiusOf(unit);
        }

        private void OnChargePushed(Unit target, System.Numerics.Vector3 displacement)
        {
            // 막힘 알림은 밀기 시작한 Kit에 넘긴다. 그사이 다른 Kit에 다시 연결돼도 그 돌진이 민 대상이다.
            var kit = Kit;
            var push = displacement.ToUnity();
            if (float.IsNaN(push.sqrMagnitude) || float.IsInfinity(push.sqrMagnitude))
            {
                return;
            }

            if (Happened != null && UnitLink.TryFind(target, out var targetLink))
            {
                Happened.Invoke(new SkillEvent(SkillEffect.ChargePushed), targetLink);
            }

            LaunchPushed(kit, target, push, blocker => OnPushBlocked(kit, target, blocker));
        }

        /// <summary>
        /// 돌진이 끝나 민 적(kit.ChargePushed)을 띄워 민다(#159). 높이가 0이면 수평 밀림(Knockback.ApplyFrontFirst)과 같다.
        /// 줄 선 적들이 이동 순서와 상관없이 같은 거리를 가도록, 돌진 방향으로 앞에 있는 적부터 옮기게 한다.
        /// </summary>
        internal static void LaunchPushed(EmberKit kit, Unit target, Vector3 push, Action<RaycastHit> blocked)
        {
            push.y = 0f;

            // 변위에는 세기(끌려간 시간이 길수록 약하다)가 이미 곱해져 있다. 높이와 시간도 같은 세기로 줄인다(높이 × 세기, 시간 × √세기).
            var arc = new LaunchArc(kit.Definition.PushDistance, kit.Definition.PushHeight, kit.Definition.PushDuration)
                .Weakened(kit.PushScaleOf(target));
            Launch.ApplyFrontFirstWithHit(target, push, new LaunchArc(push.magnitude, arc.Height, arc.Duration),
                kit.ChargeDirection.ToUnity(), blocked);
        }

        private void OnPushBlocked(EmberKit kit, Unit target, RaycastHit blocker)
        {
            var destructible = blocker.collider != null ? blocker.collider.GetComponentInParent<DestructibleLink>() : null;
            kit.TryPushBlocked(target, destructible != null ? destructible.Destructible : null);

            // 벽에 막혔으면 부딪힌 자리를 알린다(상자는 부서져 사라지므로 알리지 않는다). 이 컴포넌트가 그사이 파괴됐으면 알리지 않는다.
            if (destructible == null && this != null && UnitLink.TryFind(target, out var link))
            {
                RaiseWallHit(target, link.GetComponent<CharacterController>(), blocker);
            }
        }

        private void RaiseWallHit(Unit unit, CharacterController body, RaycastHit hit)
        {
            if ((ChargeWallHit == null && Happened == null) || hit.collider == null)
            {
                return;
            }

            ChargeWallContact.Resolve(hit, body, wallHitHeight, out var point, out var normal);
            RaiseWallHit(unit, point, normal);
        }

        private void RaiseWallHit(Unit unit, Vector3 point, Vector3 normal)
        {
            ChargeWallHit?.Invoke(unit, point, normal);
            var effect = Kit != null && ReferenceEquals(unit, Kit.Hero.Unit) ? SkillEffect.EmberHitWall : SkillEffect.EnemyHitWall;
            Happened?.Invoke(new SkillEvent(effect, point.ToNumerics(), normal.ToNumerics()), null);
        }

        /// <summary>
        /// 연결을 푼다. Kit이 null이 된다. 연결돼 있지 않으면 아무 일도 하지 않는다.
        /// 끌고 가던 적은 밀지 않고 놓고, 걸려 있는 방울 호령은 지속 시간까지 간다. 이미 시작한 밀어내기는 대상 쪽 Knockback의 것이라 그대로 간다
        /// (대상이 쓰러지거나 빠지거나 연결이 풀리면 Knockback이 버린다).
        /// </summary>
        public void Unbind()
        {
            if (Release())
            {
                KitChanged?.Invoke(this);
            }
        }

        // 연결을 풀기만 하고 알리지 않는다. 연결돼 있었으면 true.
        private bool Release()
        {
            var hadKit = Kit != null || replica != null;
            if (Kit != null)
            {
                Kit.ChargePushed -= OnChargePushed;
                if (Kit.BodyRadius == bodyRadius)
                {
                    Kit.BodyRadius = null;
                }

                if (Kit.CanStand == canStand)
                {
                    Kit.CanStand = null;
                }

                Kit.ReleaseCarry();
                Kit.HandOverHornCall();
            }

            if (motor)
            {
                motor.JumpBlocked = false;
                motor.CrouchBlocked = false;
            }

            if (replica != null)
            {
                replicaCharge.Reset(controller);
                ClearCarryPreview();
                chargeEndPending = false;
                replica = null;
                replicaAbilities = null;
            }

            Kit = null;
            View = null;
            motor = null;
            controller = null;
            return hadKit;
        }

        private void OnDisable()
        {
            // 꺼진 동안은 끌고 가는 적을 옮기지 않으므로 붙잡아 두지 않는다.
            Kit?.ReleaseCarry();
            if (replica != null)
            {
                replica.ClearPredictions();
                replicaCharge.Reset(controller);
                ClearCarryPreview();
                chargeEndPending = false;
            }
        }

        private void ClearCarryPreview()
        {
            if (carryPreview != null)
            {
                carryPreview.Clear();
            }
        }

        private void OnDestroy()
        {
            Unbind();
        }
    }
}
