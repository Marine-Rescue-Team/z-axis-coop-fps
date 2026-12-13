using Game.Core;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Proto
{
    /// <summary>
    /// 플레이어.
    /// - 이동: 내 PC가 확정 (NetworkTransform ClientToServer). 서버는 속도만 확인한다.
    /// - 사격: 내 PC가 레이캐스트로 명중 판정 → 서버에 (대상 id, 무기 id)만 보낸다. 피해량은 서버가 정한다.
    /// - 체력, 쓰러짐, 부활, 궁극기 게이지: 서버 정본 (Game.Core) → SyncVar.
    /// - 적 몸 충돌: 내 PC가 먼저 밀어낸다(예측). 서버는 자기 적 위치로 다시 재서 너무 깊이 겹치면 보정(TargetCorrect)을 보낸다.
    /// - 적 공격: 서버가 판정하고 피해를 준다. 넉백은 내 PC에 보내 적용한다(TargetKnockback).
    /// </summary>
    public class ProtoPlayer : NetworkBehaviour
    {
        public const float MoveSpeed = 5.5f;
        const float EyeHeight = 1.6f;

        [SyncVar] public int health;
        [SyncVar] public bool downed;
        [SyncVar] public int ultGauge;
        [SyncVar(hook = nameof(OnNameChanged))] public string playerName = "";
        [SyncVar] public int pingMs; // 서버가 본 이 접속자의 RTT

        public static ProtoPlayer Local { get; private set; }
        public static readonly System.Collections.Generic.List<ProtoPlayer> All = new System.Collections.Generic.List<ProtoPlayer>();
        public static readonly System.Collections.Generic.List<ProtoPlayer> ServerAll = new System.Collections.Generic.List<ProtoPlayer>();
        float nextPingUpdate;

        // 서버 전용
        Unit unit;
        double lastAcceptedFire = double.NegativeInfinity;
        Vector3 lastCheckedPosition;
        double lastMoveCheck;
        double skipMoveCheckUntil;   // 넉백·보정 직후에는 순간 이동이 정상이므로 속도 확인을 건너뛴다
        float nextBodyCheck;

        // 클라이언트 전용 (내 캐릭터)
        byte weaponId;
        float nextFire;
        float botAngle;
        float nextInvalidTest;
        public readonly System.Collections.Generic.Queue<double> PendingHits = new System.Collections.Generic.Queue<double>();
        public double HitAckSum;
        public int HitAckCount;
        public int HitsRejected;

        // ---------- 서버 ----------

        public override void OnStartServer()
        {
            var game = ProtoServerGame.Instance;
            unit = game.Registry.Create(game.PlayerDef, Team.Player, ProtoServerGame.ToNum(transform.position));
            health = unit.CurrentHealth;
            unit.Damaged += (_, __) => health = unit.CurrentHealth;
            unit.Downed += _ => downed = true;
            unit.Revived += u =>
            {
                downed = false;
                health = u.CurrentHealth;
                TargetTeleport(connectionToClient, ProtoServerGame.ToUnity(u.Position));
            };
            game.RegisterTarget(netId, unit);
            ServerAll.Add(this);
            lastCheckedPosition = transform.position;
            lastMoveCheck = NetworkTime.time;
        }

        public override void OnStopServer()
        {
            ProtoServerGame.Instance?.UnregisterTarget(netId);
            ServerAll.Remove(this);
            unit?.Remove();
        }

        [ServerCallback]
        void LateUpdate()
        {
            if (unit == null) return;
            unit.Position = ProtoServerGame.ToNum(transform.position);

            // 접속자별 RTT를 1초마다 모두에게 알린다 (동시 접속 화면의 접속자 목록용)
            if (Time.time >= nextPingUpdate && connectionToClient != null)
            {
                nextPingUpdate = Time.time + 1f;
                pingMs = (int)(connectionToClient.rtt * 1000);
            }

            // 이동 확인: 0.5초마다 최대 속도 + 여유값을 넘었는지만 센다 (프로토타입은 되돌리지 않고 기록만)
            var now = NetworkTime.time;
            var elapsed = now - lastMoveCheck;
            if (elapsed >= 0.5)
            {
                var moved = Vector3.Distance(transform.position, lastCheckedPosition);
                if (moved > MoveSpeed * elapsed * 1.5 + 1.0 && !downed && now >= skipMoveCheckUntil) ProtoServerGame.Instance.MoveViolations++;
                lastCheckedPosition = transform.position;
                lastMoveCheck = now;
            }

            // 몸 충돌 확인: 0.2초마다 서버의 적 위치로 겹침을 잰다
            if (!downed && Time.time >= nextBodyCheck) ServerCheckBody();
        }

        [Server]
        void ServerCheckBody()
        {
            nextBodyCheck = Time.time + 0.2f;
            var game = ProtoServerGame.Instance;
            game.BodyChecks++;
            var correction = Vector3.zero;
            var deepest = 0f;
            foreach (var identity in NetworkServer.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<ProtoEnemy>(out _)) continue;
                var away = transform.position - identity.transform.position;
                away.y = 0f;
                var depth = EnemyRules.BodyMinDistance - away.magnitude;
                if (depth <= 0f) continue;
                if (depth > deepest) deepest = depth;
                correction += (away.sqrMagnitude < 0.0001f ? Vector3.forward : away.normalized) * depth;
            }

            if (deepest <= 0f) return;
            game.BodyOverlaps++;
            if (deepest <= EnemyRules.ServerOverlapTolerance) return; // 보간 지연 범위 안: 클라 판단을 믿는다

            // 너무 깊이 겹침: 내 PC에 밀어낼 거리를 보낸다. 적용되기 전(왕복 시간) 중복 보정을 막으려고 0.4초 쉰다
            game.BodyCorrections++;
            nextBodyCheck = Time.time + 0.4f;
            skipMoveCheckUntil = NetworkTime.time + 0.6;
            TargetCorrect(connectionToClient, correction);
        }

        /// <summary>적 공격 명중. 피해는 서버(Game.Core)가, 넉백은 내 PC가 적용한다.</summary>
        [Server]
        public void ServerTakeEnemyHit(int damage, Vector3 knockback)
        {
            if (unit == null || !unit.CanBeDamaged) return;
            unit.TakeDamage(new DamageInfo(damage));
            skipMoveCheckUntil = NetworkTime.time + 0.6;
            TargetKnockback(connectionToClient, knockback);
        }

        [Command(channel = Channels.Reliable)]
        void CmdRequestDamage(uint targetNetId, byte weapon)
        {
            var game = ProtoServerGame.Instance;
            var known = WeaponSpec.TryGet(weapon, out var spec);
            var exists = game.TryGetTarget(targetNetId, out var target);
            var distance = 0f;
            if (exists && ProtoServerGame.TryGetPosition(targetNetId, out var targetPos))
                distance = Vector3.Distance(transform.position + Vector3.up * EyeHeight, targetPos);

            var result = HitValidator.Validate(known, spec, unit.CanBeDamaged, exists,
                exists && target.CanBeDamaged, NetworkTime.time, lastAcceptedFire, distance);
            game.HitResults[(int)result]++;

            if (result == HitResult.Accepted)
            {
                lastAcceptedFire = NetworkTime.time;
                target.TakeDamage(new DamageInfo(spec.Damage, unit));
                // 궁극기 게이지: 일반 공격 피해 1당 1 (지형 장치 피해는 제외)
                if (!(target is IcicleCore)) ultGauge += spec.Damage;
            }

            TargetHitResult(connectionToClient, (byte)result);
        }

        /// <summary>낙하 범위 안에 내 캐릭터가 있었다는 자기 보고. 자기 체력만 깎이므로 확인 없이 받는다.</summary>
        [Command]
        public void CmdReportSelfHit(int damage)
        {
            ProtoServerGame.Instance.SelfHitReports++;
            unit.TakeDamage(new DamageInfo(Mathf.Clamp(damage, 0, 1000)));
        }

        [Command]
        void CmdSetName(string name)
        {
            name = (name ?? "").Trim();
            playerName = string.IsNullOrEmpty(name) ? $"Player{netId}" : (name.Length > 16 ? name.Substring(0, 16) : name);
        }

        // ---------- 클라이언트 ----------

        public override void OnStartClient()
        {
            All.Add(this);
        }

        public override void OnStopClient()
        {
            All.Remove(this);
            if (!isLocalPlayer) ProtoDemoUI.AddEvent($"{DisplayName} 나감");
        }

        public string DisplayName => string.IsNullOrEmpty(playerName) ? $"Player{netId}" : playerName;

        void OnNameChanged(string _, string next)
        {
            if (!string.IsNullOrEmpty(next)) ProtoDemoUI.AddEvent(isLocalPlayer ? $"{next}(나) 접속" : $"{next} 접속");
        }

        public override void OnStartLocalPlayer()
        {
            Local = this;
            botAngle = Random.Range(0f, 360f);
            weaponId = (byte)(netId % 2 == 0 ? 0 : 1); // 접속자마다 무기를 섞는다 (소총/저격)

            // 카메라는 위에서 내려다보는 고정 시점을 그대로 쓴다 (모든 접속자가 한 화면에 보이도록)
            CmdSetName(ProtoArgs.Bot ? ProtoArgs.Tag : ProtoArgs.PlayerName);
        }

        public override void OnStopLocalPlayer()
        {
            if (Local == this) Local = null;
        }

        [TargetRpc]
        void TargetTeleport(NetworkConnectionToClient _, Vector3 position)
        {
            transform.position = position;
        }

        // 적 공격·몸 충돌 집계 (내 캐릭터)
        public int EnemyWindupsSeen, EnemyHitsTaken, EnemyDodges, KnockbacksApplied, CorrectionsApplied, LocalPushFrames;

        [TargetRpc]
        void TargetKnockback(NetworkConnectionToClient _, Vector3 offset)
        {
            KnockbacksApplied++;
            transform.position = ClampToMap(transform.position + offset);
        }

        [TargetRpc]
        void TargetCorrect(NetworkConnectionToClient _, Vector3 offset)
        {
            CorrectionsApplied++;
            transform.position = ClampToMap(transform.position + offset);
        }

        static Vector3 ClampToMap(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, -39f, 39f);
            p.z = Mathf.Clamp(p.z, -39f, 39f);
            return p;
        }

        /// <summary>내 PC의 몸 충돌 예측: 보이는(보간된) 적 위치에서 밀려난다.</summary>
        void ResolveBodyLocally()
        {
            var pos = transform.position;
            var pushed = false;
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<ProtoEnemy>(out _)) continue;
                var away = pos - identity.transform.position;
                away.y = 0f;
                var dist = away.magnitude;
                if (dist >= EnemyRules.BodyMinDistance) continue;
                pos += (dist < 0.0001f ? Vector3.forward : away / dist) * (EnemyRules.BodyMinDistance - dist);
                pushed = true;
            }

            if (!pushed) return;
            LocalPushFrames++;
            transform.position = ClampToMap(pos);
        }

        [TargetRpc]
        void TargetHitResult(NetworkConnectionToClient _, byte result)
        {
            if (PendingHits.Count > 0)
            {
                HitAckSum += NetworkTime.localTime - PendingHits.Dequeue();
                HitAckCount++;
            }

            if (result != (byte)HitResult.Accepted) HitsRejected++;
            else ShotsAccepted++;
        }

        // 화면 표시용 누적 사격 집계 (내 캐릭터)
        public int ShotsFired;
        public int ShotsAccepted;

        void Update()
        {
            if (!isLocalPlayer || downed) return;

            if (ProtoArgs.Bot) BotUpdate();
            else ManualUpdate();
            ResolveBodyLocally();
        }

        void ManualUpdate()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            // 카메라가 보는 방향 기준 이동 (탑뷰에서는 W = 화면 위쪽)
            var input = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input += Vector3.forward;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input += Vector3.back;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input += Vector3.left;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input += Vector3.right;
            var next = transform.position + ProtoCamera.ToWorld(input.normalized) * (MoveSpeed * Time.deltaTime);
            next.x = Mathf.Clamp(next.x, -39f, 39f);
            next.z = Mathf.Clamp(next.z, -39f, 39f);
            transform.position = next;
            transform.rotation = Quaternion.Euler(0f, ProtoCamera.Yaw, 0f);

            // 왼쪽 클릭(누르고 있으면 연사): 조준 광선이 맞힌 적·고드름을 서버에 보고한다
            // 1인칭에서 커서가 잠기기 전 첫 클릭은 커서 잠금에만 쓴다
            var cursorReady = ProtoCamera.Mode != CameraMode.FirstPerson || Cursor.lockState == CursorLockMode.Locked;
            if (mouse != null && mouse.leftButton.isPressed && cursorReady && Time.time >= nextFire &&
                ProtoCamera.TryGetAimRay(out var ray))
            {
                nextFire = Time.time + Spec.FireInterval;
                var muzzle = transform.position + Vector3.up * 1.2f;
                var end = ray.origin + ray.direction * 80f;
                var hitTarget = false;
                if (Physics.Raycast(ray, out var hit, 200f))
                {
                    end = hit.point;
                    var identity = hit.collider.GetComponentInParent<NetworkIdentity>();
                    if (identity != null && identity != netIdentity &&
                        (identity.GetComponent<ProtoEnemy>() != null || identity.GetComponent<ProtoIcicle>() != null))
                    {
                        SendHit(identity.netId);
                        hitTarget = true;
                    }
                }

                ShotsFired++;
                ProtoFx.Tracer(muzzle, end, hitTarget ? new Color(1f, 0.9f, 0.3f) : new Color(0.8f, 0.8f, 0.8f));
                ProtoFx.Flash(end, hitTarget ? 0.35f : 0.15f, hitTarget ? new Color(1f, 0.9f, 0.3f) : Color.gray, 0.15f);
            }
        }

        WeaponSpec Spec => WeaponSpec.TryGet(weaponId, out var s) ? s : default;

        void BotUpdate()
        {
            // 원을 그리며 걷는다. 원은 고드름 낙하 범위를 지나간다.
            botAngle += 25f * Time.deltaTime;
            var center = new Vector3(4f, 0f, 0f);
            var goal = center + Quaternion.Euler(0f, botAngle, 0f) * Vector3.forward * 8f;
            transform.position = Vector3.MoveTowards(transform.position, goal, MoveSpeed * Time.deltaTime);

            if (Time.time >= nextFire)
            {
                nextFire = Time.time + Spec.FireInterval * 1.1f;
                var target = PickTarget();
                if (target != null)
                {
                    var eye = transform.position + Vector3.up * EyeHeight;
                    var aim = target.position + Vector3.up * 1f - eye;
                    FireRay(eye, aim.normalized);
                }
            }

            // 일부러 잘못된 요청을 보내 서버 확인이 걸러내는지 본다
            if (Time.time >= nextInvalidTest)
            {
                nextInvalidTest = Time.time + 5f;
                SendHit(999999u);                                   // NoTarget
                var far = FarthestEnemy();
                if (far != null) SendHit(far.netId);                // 너무 멀면 OutOfRange, 아니면 FireRate
                if (far != null) SendHit(far.netId);                // 연속 요청 → FireRate
            }
        }

        Transform PickTarget()
        {
            // 부술 수 있는 고드름이 사거리 안이면 우선, 아니면 가장 가까운 적
            var icicle = ProtoIcicle.Instance;
            if (icicle != null && icicle.state == IcicleState.Breakable &&
                Vector3.Distance(icicle.transform.position, transform.position) < Spec.Range)
                return icicle.transform;

            Transform best = null;
            var bestDist = Spec.Range;
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<ProtoEnemy>(out var enemy)) continue;
                var d = Vector3.Distance(enemy.transform.position, transform.position);
                if (d < bestDist) { bestDist = d; best = enemy.transform; }
            }
            return best;
        }

        ProtoEnemy FarthestEnemy()
        {
            ProtoEnemy best = null;
            var bestDist = 0f;
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<ProtoEnemy>(out var enemy)) continue;
                var d = Vector3.Distance(enemy.transform.position, transform.position);
                if (d > bestDist) { bestDist = d; best = enemy; }
            }
            return best;
        }

        void FireRay(Vector3 origin, Vector3 direction)
        {
            if (!Physics.Raycast(origin, direction, out var hit, Spec.Range)) return;
            var identity = hit.collider.GetComponentInParent<NetworkIdentity>();
            if (identity == null || identity == netIdentity) return;
            SendHit(identity.netId);
        }

        void SendHit(uint targetNetId)
        {
            PendingHits.Enqueue(NetworkTime.localTime);
            CmdRequestDamage(targetNetId, weaponId);
        }
    }
}
