using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 내 PC의 돌진이 끌고 가는 적을 내 화면에서 먼저 옮겨 보인다(#195). 적의 위치는 서버가 끌고 간 결과가 와야 바뀌어, 그대로 두면 내가 적을
    /// 지나치고 적이 뒤에서 따라온다. 표시만 한다. 피해, 기절, 최종 위치는 서버가 정하고 서버로 보내는 것도 없다.
    /// <list type="bullet">
    /// <item>규칙은 서버와 같은 것을 돌린다: 돌진마다 EmberKit을 하나 만들어 "다른 PC가 옮기는 돌진"(ChargeMovedRemotely)으로 흘리고,
    /// ChargeCarry로 끌고, Launch로 날린다. 대상이 복제 유닛이라 피해와 기절은 걸리지 않고, 상자는 부수지 않고 지나간다.</item>
    /// <item>순서: 받은 위치로 옮기는 쪽(EnemySync.Update)이 매 프레임 적을 옮긴 뒤, 무기(PlayerWeapon)가 조준하기 전에 돈다. 그때의 자리를 받은 위치로
    /// 기억하고, 보이던 자리로 되돌려 이어 움직인다. 그 적의 이동(UnitMotorDriver, Knockback)도 여기서만 돌린다(SteppedOutside).</item>
    /// <item>넘어가기: 받은 위치는 왕복 지연과 보간만큼 늦게 같은 길을 온다. 땅에 내린 적은 받은 위치가 그 자리에 올 때까지 기다렸다가 남은 차이를 줄이며
    /// 넘긴다. 서버가 다른 자리에 내렸으면 받은 위치가 더 다가오지 않을 때 넘긴다. 거절됐거나 적이 쓰러지면 바로 넘긴다.</item>
    /// <item>내 화면에서만 닿은 적: 내가 보는 적은 서버보다 늦어, 옆으로 걷는 적은 서버에서 닿지 않을 수 있다. 닿았는지는 그만큼 앞선 옆 위치로 보고,
    /// 그래도 틀렸으면(서버가 준 피해가 올 때가 지나도 없음) 돌진이 끝나기를 기다리지 않고 바로 넘긴다.</item>
    /// </list>
    /// EmberKitDriver가 처음 돌진할 때 붙이고, 연결이 풀리거나 꺼지면 Clear로 모두 되돌린다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(5)]
    internal sealed class ChargeCarryPreview : MonoBehaviour
    {
        // 서버의 움직임이 끝났다는 알림이 온 뒤 받은 위치가 거기까지 보간되기를 기다리는 시간, 초. 임시 값.
        private const float FollowSlack = 0.25f;

        // 받은 위치가 이만큼 가까이 왔으면 따라온 것으로 본다, m. 임시 값.
        private const float CaughtUpDistance = 0.3f;

        // 받은 위치가 이만큼 더 다가오지 않으면 서버의 움직임이 끝난 것으로 본다, 초. 임시 값.
        private const float StillTime = 0.1f;

        // 내가 보는 적이 답(answerDelay)보다 더 늦는 시간, 초. 적을 이어 그리느라 늦는다. 접속 빌드에서 잰 값이다.
        private const float EnemyFollowDelay = 0.08f;

        // 서버가 닿았다는 피해가 올 때에서 더 기다리는 시간, 초. 임시 값.
        private const float AnswerSlack = 0.15f;

        // 서버가 돌진을 시작한 답이 없으면 내 돌진이 끝나고 이만큼 뒤에 넘긴다, 초. 임시 값.
        private const float NoAnswerLimit = 1f;

        // 적의 걷는 속도를 재는 가장 짧은 시간, 초. 임시 값.
        private const float MinVelocityTime = 0.05f;

        // 앞서 보는 옆 거리에서 빼는 여유와 그 한도, m. 여유가 없으면 조금씩 흔들리며 다가오는 적을 놓친다. 임시 값.
        private const float LeadSlack = 0.2f;
        private const float MaxLead = 2f;

        // 받은 위치로 넘어가는 빠르기, m/s와 걸리는 시간의 범위, 초. 임시 값.
        private const float ReturnSpeed = 6f;
        private const float MinReturnTime = 0.15f;
        private const float MaxReturnTime = 0.6f;

        private static readonly Action<RaycastHit> StopAtBlocker = _ => { };

        private readonly ChargeCarry carry = new ChargeCarry();
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<(UnitLink Link, Unit Unit, Vector3 From)> candidates = new List<(UnitLink, Unit, Vector3)>();
        private Action<CharacterController, DestructibleLink> passCrate;

        private EmberKit kit;
        private Unit ghost;
        private UnitLink ember;
        private CharacterController controller;
        private ReplicaCharge charge;
        private ReplicaEmberKitView replica;
        private int serverCharges;
        private Vector3 carriedFrom;

        // 이 돌진이 시작된 뒤와 내 화면에서 끝난 뒤 흐른 시간.
        private float elapsed;
        private float sinceEnd;

        // 서버가 이 돌진을 시작한 것을 알았는지와, 요청부터 그때까지 걸린 시간. 답이 오기 전에는 지난 돌진의 값을 쓴다.
        private bool answered;
        private float answerDelay = 0.15f;

        /// <summary>돌진을 시작했다. 시작점은 지금 자리다. view에는 이 돌진의 예측이 이미 들어 있어야 한다.</summary>
        public void Begin(UnitLink emberLink, CharacterController body, ReplicaEmberKitView view, ReplicaCharge ownCharge)
        {
            kit?.ReleaseCarry();
            kit = null;
            if (emberLink == null || emberLink.Unit == null || body == null)
            {
                return;
            }

            ember = emberLink;
            controller = body;
            replica = view;
            charge = ownCharge;
            serverCharges = view.State.ChargeCount;
            carriedFrom = transform.position;
            elapsed = 0f;
            sinceEnd = 0f;
            answered = false;
            candidates.Clear();

            var registry = new UnitRegistry();
            foreach (var link in UnitLink.Linked)
            {
                if (link != null && link.Unit.IsReplica && link.Unit.Team != ember.Unit.Team)
                {
                    registry.AddReplica(link.Unit);
                    candidates.Add((link, link.Unit, link.transform.position));
                }
            }

            // 진짜 엠버 유닛에 거는 것이 남지 않게 돌진마다 유닛을 따로 만든다. 무기는 쓰지 않는다.
            var unit = ember.Unit;
            ghost = Unit.CreateReplica(unit.Definition, unit.Team, carriedFrom.ToNumerics(), unit.CaptureSnapshot());
            kit = new EmberKit(registry, ghost, new AttackDefinition(1, 1f, 1f, 0, 0f), view.Definition, Array.Empty<Hero>)
            {
                ChargeMovedRemotely = true,
                BodyRadius = other => ReferenceEquals(other, ghost) ? ChargeCarry.Radius(controller) : ChargeCarry.RadiusOf(other),
            };
            kit.ChargePushed += OnPushed;
            kit.TryCharge(ownCharge.ChargeDirection);
            kit.BeginRemoteCharge(ghost.Position);
        }

        /// <summary>서버가 이 적을 밀었다. 여기서 이미 민 것으로 보였으면 true.</summary>
        public bool OnServerPushed(UnitLink link)
        {
            var entry = link != null ? Find(link.Unit) : null;
            if (entry == null)
            {
                return false;
            }

            entry.ServerPushed = true;
            return entry.Pushed;
        }

        /// <summary>모두 그만두고 받은 위치로 바로 되돌린다.</summary>
        public void Clear()
        {
            kit?.ReleaseCarry();
            kit = null;
            foreach (var entry in entries)
            {
                if (entry.IsCurrent)
                {
                    StopMoving(entry);
                    entry.Link.transform.position = entry.Received;
                }
                else
                {
                    Forget(entry);
                }
            }

            entries.Clear();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행한다. Update가 부른다(EditMode 테스트에서 직접 부를 수 있게 internal).</summary>
        internal void Step(float dt)
        {
            if (kit == null && entries.Count == 0)
            {
                return;
            }

            TakeReceived();

            // 서버가 이 돌진을 처리했고 끝냈는지. 돌진 횟수가 늘지 않았으면 거절한 것이다.
            var serverDone = !replica.IsWaiting(AbilitySlot.Skill1) && !replica.State.Skill1.Active;
            var rejected = serverDone && replica.State.ChargeCount == serverCharges;
            elapsed += dt;
            sinceEnd += charge.IsCharging ? 0f : dt;
            if (!answered && replica.State.ChargeCount != serverCharges)
            {
                answered = true;
                answerDelay = elapsed;
            }

            // 판이 끝나면 서버의 돌진은 끝나지 않는다.
            serverDone |= sinceEnd > (answered ? answerDelay + FollowSlack : NoAnswerLimit);
            if (rejected)
            {
                kit?.ReleaseCarry();
                kit = null;
            }

            FollowCharge(dt);
            MoveEntries(dt);
            HandOver(dt, serverDone, rejected);
        }

        // 받은 위치를 기억하고 적을 보이던 자리로 되돌린다. 사라졌거나 다른 적이 된 오브젝트는 잊는다.
        private void TakeReceived()
        {
            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (!entry.IsCurrent)
                {
                    Forget(entry);
                    entries.RemoveAt(i);
                    continue;
                }

                var body = entry.Link.transform;
                if (body.position != entry.Shown)
                {
                    entry.Received = body.position;
                }

                body.position = entry.Shown;
            }

            // 컨트롤러는 물리 쪽 위치를 따로 들고 있어 맞춰 줘야 한다.
            Physics.SyncTransforms();
        }

        // 서버의 EmberKitDriver가 받은 돌진으로 하는 것과 같은 순서다. 내 캐릭터는 이번 프레임의 이동을 이미 마쳤다.
        private void FollowCharge(float dt)
        {
            if (kit == null)
            {
                return;
            }

            if (ember.Unit == null || ember.Unit.State != UnitLifeState.Alive)
            {
                kit.ReleaseCarry();
                kit = null;
                return;
            }

            ghost.Position = transform.position.ToNumerics();
            LeadCandidates();
            kit.Tick(dt);
            foreach (var candidate in candidates)
            {
                candidate.Link.SyncPosition();
            }

            TakeCarried();
            carry.Step(kit, controller, dt, null, carriedFrom, passCrate ??= PassCrate);
            TakeCarried();
            carriedFrom = transform.position;
            if (charge.IsCharging)
            {
                // 끌던 적이 벽에 막혀 끝났으면 여기서 민다.
                kit.FinishCarry();
                return;
            }

            kit.EndRemoteCharge();
            TakeCarried();
            kit.FinishCarry();
            kit = null;
        }

        // 닿았는지 보기 전에, 아직 끌지 않는 적을 서버가 볼 옆 위치로 옮겨 둔다. 앞뒤로 옮기면 멀리서 끌려오므로 옆으로만 옮긴다.
        private void LeadCandidates()
        {
            var forward = kit.ChargeDirection.ToUnity();
            var right = new Vector3(forward.z, 0f, -forward.x);
            for (var i = candidates.Count - 1; i >= 0; i--)
            {
                var (link, unit, from) = candidates[i];
                if (link == null || !ReferenceEquals(link.Unit, unit) || Find(unit) != null)
                {
                    candidates.RemoveAt(i);
                    continue;
                }

                var position = link.transform.position;
                if (elapsed >= MinVelocityTime)
                {
                    var speed = Vector3.Dot(position - from, right) / elapsed;
                    var lead = speed * (answerDelay + EnemyFollowDelay);
                    position += right * (Mathf.Sign(lead) * Mathf.Clamp(Mathf.Abs(lead) - LeadSlack, 0f, MaxLead));
                }

                unit.Position = position.ToNumerics();
            }
        }

        // 새로 끌고 가게 된 적의 이동을 맡는다.
        private void TakeCarried()
        {
            foreach (var unit in kit.Carried)
            {
                var entry = Find(unit);
                if ((entry != null && !entry.Returning) || !UnitLink.TryFind(unit, out var link)
                    || !link.TryGetComponent<UnitMotorDriver>(out var motor))
                {
                    continue;
                }

                if (entry != null)
                {
                    entries.Remove(entry);
                }

                var position = link.transform.position;
                motor.SteppedOutside = true;
                motor.enabled = true;
                motor.ResetMotion();
                entries.Add(new Entry
                {
                    Unit = unit, Link = link, Motor = motor, Shown = position, Received = entry?.Received ?? position,
                    TouchedAt = elapsed, HealthBefore = unit.CurrentHealth,
                    Hurts = unit.CanBeDamaged && replica.Definition.ChargeDamage > 0,
                });
            }
        }

        private void OnPushed(Unit target, System.Numerics.Vector3 displacement)
        {
            var entry = Find(target);
            if (entry == null)
            {
                return;
            }

            entry.Pushed = true;
            replica.RaiseChargePushed(entry.Link.transform);
            EmberKitDriver.LaunchPushed(kit, target, displacement.ToUnity(), StopAtBlocker);
        }

        private void MoveEntries(float dt)
        {
            Knockback.StepFrontFirst(dt, steppedOutside: true);
            foreach (var entry in entries)
            {
                if (!entry.Returning)
                {
                    entry.Motor.Step(dt);
                    entry.Shown = entry.Link.transform.position;
                }
            }
        }

        private void HandOver(float dt, bool serverDone, bool rejected)
        {
            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (!entry.Returning)
                {
                    entry.SinceServerDone += serverDone ? dt : 0f;
                    var gap = Vector3.Distance(entry.Shown, entry.Received);
                    entry.StillFor = serverDone && entry.IsResting && gap > entry.Gap - 0.005f ? entry.StillFor + dt : 0f;
                    entry.Gap = gap;

                    // 서버가 닿았으면 피해가 먼저 온다. 피해를 받지 않는 적은 알 수 없어 끝까지 기다린다.
                    var missed = answered && entry.Hurts && !entry.ServerPushed && entry.Unit.CurrentHealth >= entry.HealthBefore
                        && elapsed > entry.TouchedAt + answerDelay + AnswerSlack;
                    var wait = FollowSlack + (entry.ServerPushed ? replica.Definition.PushDuration : 0f);
                    var caughtUp = serverDone && entry.IsResting
                        && (gap <= CaughtUpDistance || entry.StillFor >= StillTime || entry.SinceServerDone >= wait);
                    if (!rejected && !missed && !caughtUp && entry.Unit.State == UnitLifeState.Alive)
                    {
                        continue;
                    }

                    kit?.ReleaseCarried(entry.Unit);
                    StopMoving(entry);
                    entry.Returning = true;
                    entry.Offset = entry.Shown - entry.Received;
                    entry.ReturnTime = Mathf.Clamp(entry.Offset.magnitude / ReturnSpeed, MinReturnTime, MaxReturnTime);
                }

                entry.Returned += dt;
                var left = 1f - Mathf.SmoothStep(0f, 1f, entry.Returned / entry.ReturnTime);
                entry.Shown = entry.Received + entry.Offset * left;
                entry.Link.transform.position = entry.Shown;
                if (left <= 0f)
                {
                    entries.RemoveAt(i);
                }
            }
        }

        private void PassCrate(CharacterController body, DestructibleLink crate)
        {
            foreach (var part in crate.GetComponentsInChildren<Collider>())
            {
                if (!Physics.GetIgnoreCollision(body, part))
                {
                    Physics.IgnoreCollision(body, part, true);
                    Find(body.GetComponent<UnitLink>().Unit)?.Passed.Add(part);
                }
            }
        }

        // 여기서 하던 이동을 멈추고, 받은 위치로만 움직이는 적(EnemyReplicas)의 상태로 되돌린다. 모터를 끄면 띄움과 그 붙잡힘도 끝난다.
        private static void StopMoving(Entry entry)
        {
            if (entry.Returning)
            {
                return;
            }

            if (entry.Link.TryGetComponent<Knockback>(out var knockback))
            {
                knockback.ClearPushes();
            }

            entry.Motor.ResetMotion();
            entry.Motor.enabled = false;
            Forget(entry);
        }

        private static void Forget(Entry entry)
        {
            if (entry.Motor == null || entry.Returning)
            {
                return;
            }

            entry.Motor.SteppedOutside = false;
            if (entry.Motor.TryGetComponent<CharacterController>(out var body))
            {
                foreach (var part in entry.Passed)
                {
                    if (part != null)
                    {
                        Physics.IgnoreCollision(body, part, false);
                    }
                }
            }

            entry.Passed.Clear();
        }

        private Entry Find(Unit unit)
        {
            foreach (var entry in entries)
            {
                if (ReferenceEquals(entry.Unit, unit))
                {
                    return entry;
                }
            }

            return null;
        }

        private void OnDisable()
        {
            Clear();
        }

        private sealed class Entry
        {
            public Unit Unit;
            public UnitLink Link;
            public UnitMotorDriver Motor;
            public readonly List<Collider> Passed = new List<Collider>();

            // 지금 보이는 자리와 마지막으로 받은 자리.
            public Vector3 Shown;
            public Vector3 Received;

            // 여기서 밀었는지, 서버도 밀었는지, 서버의 돌진이 끝난 뒤 흐른 시간.
            public bool Pushed;
            public bool ServerPushed;
            public float SinceServerDone;

            // 닿은 때와 그때의 체력, 서버가 닿았으면 체력이 줄 적인지.
            public float TouchedAt;
            public int HealthBefore;
            public bool Hurts;

            // 받은 위치와의 거리와, 그것이 더 줄지 않은 시간.
            public float Gap;
            public float StillFor;

            // 받은 위치로 넘어가는 중. Offset을 ReturnTime 동안 줄인다.
            public bool Returning;
            public Vector3 Offset;
            public float ReturnTime;
            public float Returned;

            // 풀에 돌아간 오브젝트는 이미 다른 적일 수 있어 유닛으로 견준다.
            public bool IsCurrent => Link != null && Motor != null && ReferenceEquals(Link.Unit, Unit);

            // 끌려가지도 날아가지도 않는지. 복제 유닛은 여기서만 붙잡힌다.
            public bool IsResting => !Unit.IsHeld && !(Link.TryGetComponent<Knockback>(out var knockback) && knockback.IsPushing);
        }
    }
}
