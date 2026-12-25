using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using Game.Runtime.Feedback;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 플레이어의 위치와 자세를 맞춘다(#190). 이동은 움직이는 PC가 정하고, 서버는 속도만 확인해 다른 PC에 전한다. 다른 PC는 조금 늦춰 부드럽게 잇는다.
    /// <para>
    /// 출발·재시작·부활 자리와 과속을 되돌린 자리는 서버가 정한다. 그때마다 자리 번호를 올려 그 PC에 알리고, 옛 번호로 온 위치는 버린다.
    /// 버리지 않으면 옮기기 전에 떠난 위치가 늦게 도착해 캐릭터를 되돌린다. NetworkTransform에는 이 번호가 없어 쓰지 않는다.
    /// </para>
    /// 접속이 끊긴 캐릭터는 서버가 움직이고(RoomPlayer.KeepWithoutConnection) 그 위치를 같은 길로 전한다.
    /// </summary>
    [RequireComponent(typeof(RoomPlayer))]
    public sealed class PlayerMoveSync : NetworkBehaviour
    {
        // 보내는 간격, 초. 임시 값.
        private const double SendInterval = 1.0 / 30.0;

        private const int BufferLimit = 32;

        private readonly SortedList<double, Received> buffer = new SortedList<double, Received>();
        private readonly MoveBudget budget = new MoveBudget();
        private EmberPlayer ember;
        private UnitMotorDriver motor;
        private PlayerLook look;
        private CharacterController body;
        private CharacterAnimationDriver bodyAnimation;
        private double nextSendAt;

        // 지금 자리 번호. 서버가 올리고, 클라는 받은 값을 쓴다.
        private byte placement;

        // 내 PC: 마지막으로 보낸 순서.
        private uint sequence;

        // 서버: 자리를 정했던 유닛, 그 유닛이 쓰러져 있었는지, 마지막으로 받아들인 이동.
        private Unit placedUnit;
        private bool wasDowned;
        private PlayerMoveState accepted;
        private double accruedAt;

        /// <summary>이 캐릭터가 보는 위아래 각도, 도(PlayerLook.Pitch와 같다). 남의 캐릭터는 받은 값이다. 상체 방향(#300)이 읽을 값.</summary>
        public float Pitch { get; private set; }

        /// <summary>서버: 과속으로 되돌린 횟수. 확인용.</summary>
        public int CorrectionCount { get; private set; }

        private void Awake()
        {
            ember = GetComponent<EmberPlayer>();
            motor = GetComponent<UnitMotorDriver>();
            look = GetComponent<PlayerLook>();
            body = GetComponent<CharacterController>();
            bodyAnimation = GetComponent<CharacterAnimationDriver>();
        }

        public override void OnStartServer()
        {
            motor.KnockedBack += OnKnockedBack;
            RefreshPlacement();
        }

        public override void OnStopServer()
        {
            motor.KnockedBack -= OnKnockedBack;
        }

        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            if (initialState)
            {
                writer.WriteByte(placement);
            }
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            if (initialState)
            {
                placement = reader.ReadByte();
            }
        }

        private void Update()
        {
            if (!isServer && !isLocalPlayer)
            {
                Follow();
            }
        }

        // 이번 프레임의 이동과 부활·재시작이 끝난 뒤에 본다.
        private void LateUpdate()
        {
            if (isServer)
            {
                RefreshPlacement();
            }

            var now = NetworkTime.localTime;
            if (now < nextSendAt)
            {
                return;
            }

            nextSendAt = System.Math.Max(nextSendAt + SendInterval, now);
            if (isServer)
            {
                RpcMove(CaptureOnServer());
            }
            else if (isLocalPlayer && NetworkClient.ready && ember.PlayerUnit != null
                && ember.PlayerUnit.State == UnitLifeState.Alive)
            {
                Pitch = look.Pitch;
                CmdMove(new PlayerMoveState
                {
                    Placement = placement,
                    Sequence = ++sequence,
                    Position = transform.position,
                    Yaw = transform.eulerAngles.y,
                    Pitch = Pitch,
                    Grounded = motor.IsGrounded,
                    Crouched = motor.IsCrouched,
                });
            }
        }

        // ---- 서버 ----

        [Command(channel = Channels.Unreliable)]
        private void CmdMove(PlayerMoveState move)
        {
            // 부활이나 재시작 바로 다음에 온 옛 위치를 받아들이지 않게 먼저 자리를 맞춘다.
            RefreshPlacement();
            if (move.Placement != placement || move.Sequence <= accepted.Sequence || !move.IsValid
                || placedUnit == null || placedUnit.State != UnitLifeState.Alive)
            {
                return;
            }

            AccrueBudget();
            var moved = move.Position - transform.position;
            if (!budget.TrySpend(new Vector2(moved.x, moved.z).magnitude, moved.y))
            {
                CorrectionCount++;
                Debug.LogWarning($"[RoomServer] {name}: 너무 빨리 움직여 되돌린다({moved.magnitude:0.0}m).");
                // 한도는 다시 채우지 않는다. 채우면 되돌려질 때마다 한도만큼 더 뛸 수 있다.
                Place();
                return;
            }

            accepted = move;
            Pitch = move.Pitch;
            transform.SetPositionAndRotation(move.Position, Quaternion.Euler(0f, move.Yaw, 0f));
            motor.SetRemoteCrouch(move.Crouched);
            bodyAnimation.SetRemotePose(move.Grounded, move.Crouched);
        }

        // 새 유닛(출발, 재시작)이거나 부활했으면 서버가 오브젝트를 이미 그 자리로 옮겼다. 번호를 올리고 그 PC에 알린다.
        private void RefreshPlacement()
        {
            var unit = ember.PlayerUnit;
            var downed = unit != null && unit.State == UnitLifeState.Downed;
            var placed = !ReferenceEquals(unit, placedUnit) || (wasDowned && !downed);
            placedUnit = unit;
            wasDowned = downed;
            if (placed && unit != null)
            {
                budget.Refill(MaxSpeed(), MaxUpSpeed());
                accruedAt = NetworkTime.localTime;
                Place();
            }
        }

        // 지금 서버의 자리를 그 PC의 새 자리로 정한다.
        private void Place()
        {
            placement++;
            if (connectionToClient != null)
            {
                TargetPlace(placement, transform.position);
            }
        }

        private void AccrueBudget()
        {
            var now = NetworkTime.localTime;
            budget.Accrue((float)(now - accruedAt), MaxSpeed(), MaxUpSpeed());
            accruedAt = now;
        }

        // 돌진을 서버에 알리는 것은 #195다. 그전에는 서버가 돌진 중인지 몰라 늘 돌진 속도까지 받아들인다. #195가 붙으면 Kit.IsCharging일 때만 넓힌다.
        private float MaxSpeed()
        {
            var speed = placedUnit.Definition.Movement.MaxSpeed;
            var kit = ember.Kit;
            return kit == null ? speed : Mathf.Max(speed * kit.Hero.MoveSpeedMultiplier, kit.Definition.ChargeSpeed);
        }

        // 점프하거나, 경사와 계단을 달려 오르는 빠르기.
        private float MaxUpSpeed()
        {
            return Mathf.Max(placedUnit.Definition.Movement.JumpSpeed, MaxSpeed());
        }

        private void OnKnockedBack(Vector3 displacement, float duration)
        {
            if (placedUnit == null)
            {
                return;
            }

            // 지난 시간을 먼저 쌓아야 새 몫의 남은 시간이 그만큼 깎이지 않는다.
            AccrueBudget();
            budget.Grant(new Vector2(displacement.x, displacement.z).magnitude, duration);
        }

        private PlayerMoveState CaptureOnServer()
        {
            return new PlayerMoveState
            {
                Placement = placement,
                Position = transform.position,
                Yaw = transform.eulerAngles.y,
                Pitch = Pitch,
                Grounded = motor.MovedRemotely ? accepted.Grounded : motor.IsGrounded,
                Crouched = motor.IsCrouched,
            };
        }

        // ---- 움직이는 PC ----

        [TargetRpc]
        private void TargetPlace(byte newPlacement, Vector3 position)
        {
            placement = newPlacement;

            // 켜진 CharacterController는 직접 옮긴 자리를 되돌릴 수 있어 잠깐 끈다.
            var bodyEnabled = body.enabled;
            body.enabled = false;
            transform.position = position;
            body.enabled = bodyEnabled;
            motor.ResetMotion();
        }

        // ---- 다른 PC ----

        [ClientRpc(channel = Channels.Unreliable, includeOwner = false)]
        private void RpcMove(PlayerMoveState move)
        {
            if (isLocalPlayer || (move.Placement != placement && !PlayerMoveState.IsNewerPlacement(move.Placement, placement)))
            {
                return;
            }

            // 서버가 자리를 옮겼으면 사이를 잇지 않고 바로 옮긴다.
            if (move.Placement != placement || buffer.Count == 0)
            {
                placement = move.Placement;
                buffer.Clear();
                Apply(move, move.Position, move.Yaw, move.Pitch);
            }

            SnapshotInterpolation.InsertIfNotExists(buffer, BufferLimit, new Received
            {
                remoteTime = NetworkClient.connection.remoteTimeStamp,
                localTime = NetworkTime.localTime,
                Move = move,
            });
        }

        private void Follow()
        {
            if (buffer.Count == 0)
            {
                return;
            }

            // Mirror의 시간선은 서버 전송 간격만큼만 늦다. 여기서는 더 뜸하게 보내므로 한 간격 더 늦춘다.
            // 받은 시각(remoteTimeStamp)은 배속이 없는 시계라 time이 아니라 unscaledTime과 견준다. 둘은 씬을 여는 동안 벌어진다.
            SnapshotInterpolation.StepInterpolation(buffer, NetworkTime.unscaledTime - SendInterval,
                out var from, out var to, out var t);
            var ratio = (float)t;
            Apply(ratio < 0.5f ? from.Move : to.Move,
                Vector3.Lerp(from.Move.Position, to.Move.Position, ratio),
                Mathf.LerpAngle(from.Move.Yaw, to.Move.Yaw, ratio),
                Mathf.Lerp(from.Move.Pitch, to.Move.Pitch, ratio));
        }

        private void Apply(PlayerMoveState pose, Vector3 position, float yaw, float pitch)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            Pitch = pitch;
            motor.SetRemoteCrouch(pose.Crouched);
            bodyAnimation.SetRemotePose(pose.Grounded, pose.Crouched);
        }

        private struct Received : Snapshot
        {
            public PlayerMoveState Move;

            public double remoteTime { get; set; }

            public double localTime { get; set; }
        }
    }
}
