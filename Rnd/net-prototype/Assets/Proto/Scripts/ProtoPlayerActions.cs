using System.Collections.Generic;
using Game.Core;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Proto
{
    /// <summary>
    /// 액션·이벤트·물리 테스트. 모든 액션은 같은 경로를 탄다:
    /// 클라 입력 → CmdAction(종류, 지점) → 서버 확인(쿨타임·사거리) → 서버 실행(물리·충돌·범위) → Rpc로 전원에게 결과
    /// 보낸 사람은 TargetAck로 처리 결과와 왕복 시간을 받는다.
    /// 키: 1 이벤트 방송, 2 투사체, 3 폭발, 4 물리 상자 (마우스가 가리키는 바닥 지점 기준)
    /// </summary>
    public class ProtoPlayerActions : NetworkBehaviour
    {
        public GameObject projectilePrefab;
        public GameObject boxPrefab;

        // 서버 전용
        readonly double[] lastAccepted = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
        ProtoPlayer player;

        // 클라이언트 전용 (내 캐릭터): 액션별 마지막 왕복 시간(ms)과 결과
        public static readonly float[] LastAckMs = new float[ActionRules.Count];
        public static readonly string[] LastResult = new string[ActionRules.Count];
        readonly float[] botNext = new float[ActionRules.Count];

        void Awake() => player = GetComponent<ProtoPlayer>();

        public override void OnStartLocalPlayer()
        {
            // 봇은 액션마다 다른 간격으로 쓴다 (자동 측정용)
            for (var i = 0; i < botNext.Length; i++) botNext[i] = Time.time + Random.Range(1f, 4f);
        }

        void Update()
        {
            if (!isLocalPlayer || player.downed) return;
            if (ProtoArgs.Bot) BotUpdate();
            else ManualUpdate();
        }

        void ManualUpdate()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) Request(ActionType.Event);
            if (kb.digit2Key.wasPressedThisFrame) Request(ActionType.Projectile);
            if (kb.digit3Key.wasPressedThisFrame) Request(ActionType.Explosion);
            if (kb.digit4Key.wasPressedThisFrame) Request(ActionType.SpawnBox);
        }

        static readonly float[] BotInterval = { 4f, 2f, 6f, 10f };

        void BotUpdate()
        {
            for (var i = 0; i < ActionRules.Count; i++)
            {
                if (Time.time < botNext[i]) continue;
                botNext[i] = Time.time + BotInterval[i];
                var type = (ActionType)i;
                var target = NearestEnemy(type == ActionType.Explosion ? 25f : 40f);
                var point = target != null ? target.position
                    : transform.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * 6f;
                if (type == ActionType.SpawnBox) point = transform.position + new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f));
                Send(type, point);
            }
        }

        /// <summary>마우스가 가리키는 바닥 지점으로 액션을 요청한다.</summary>
        public void Request(ActionType type)
        {
            // 조준 지점: 탑뷰·3인칭은 마우스, 1인칭은 화면 가운데가 가리키는 바닥. 바닥을 못 찾으면 앞쪽 8m
            var point = transform.position + ProtoCamera.ToWorld(Vector3.forward) * 8f;
            if (ProtoCamera.TryGetAimRay(out var ray))
            {
                if (Physics.Raycast(ray, out var hit, 200f)) point = hit.point;
                else if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out var enter)) point = ray.GetPoint(enter);
            }

            Send(type, point);
        }

        void Send(ActionType type, Vector3 point) => CmdAction(type, point, NetworkTime.localTime);

        Transform NearestEnemy(float range)
        {
            Transform best = null;
            var bestDist = range;
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || identity.GetComponent<ProtoEnemy>() == null) continue;
                var d = Vector3.Distance(identity.transform.position, transform.position);
                if (d < bestDist) { bestDist = d; best = identity.transform; }
            }
            return best;
        }

        // ---------- 서버 ----------

        [Command]
        void CmdAction(ActionType type, Vector3 point, double sentLocalTime)
        {
            var game = ProtoServerGame.Instance;
            var i = (int)type;
            if (i < 0 || i >= ActionRules.Count) return;

            point.y = 0f;
            var distance = Vector3.Distance(new Vector3(transform.position.x, 0f, transform.position.z), point);
            var reject = ActionRules.Validate(type, NetworkTime.time, lastAccepted[i], distance, !player.downed);
            if (reject == null && type == ActionType.SpawnBox && ProtoBox.ServerCount >= ActionRules.MaxBoxes) reject = "limit";

            if (reject != null)
            {
                game.ActionRejected[i]++;
                TargetAck(connectionToClient, type, sentLocalTime, reject);
                return;
            }

            lastAccepted[i] = NetworkTime.time;
            game.ActionAccepted[i]++;
            switch (type)
            {
                case ActionType.Event: RpcEvent(player.DisplayName, netId, sentLocalTime); break;
                case ActionType.Projectile: FireProjectile(point); break;
                case ActionType.Explosion: Explode(point); break;
                case ActionType.SpawnBox: SpawnBox(point); break;
            }

            TargetAck(connectionToClient, type, sentLocalTime, "ok");
        }

        [Server]
        void FireProjectile(Vector3 point)
        {
            var dir = point - transform.position;
            dir.y = 0f;
            dir = dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized;
            var go = Instantiate(projectilePrefab, transform.position + Vector3.up * 1f + dir * 1.2f, Quaternion.identity);
            go.GetComponent<ProtoProjectile>().ownerNetId = netId;
            NetworkServer.Spawn(go);
            go.GetComponent<Rigidbody>().linearVelocity = dir * ActionRules.ProjectileSpeed;
        }

        [Server]
        void Explode(Vector3 point)
        {
            var game = ProtoServerGame.Instance;
            var enemies = new HashSet<uint>();
            var hits = 0;
            foreach (var c in Physics.OverlapSphere(point + Vector3.up, ActionRules.ExplosionRadius))
            {
                var identity = c.GetComponentInParent<NetworkIdentity>();
                if (identity == null) continue;
                if (identity.TryGetComponent<ProtoEnemy>(out var enemy) && enemies.Add(identity.netId))
                {
                    // 넉백은 피해보다 먼저 (피해로 제거될 수 있다)
                    var away = enemy.transform.position - point;
                    away.y = 0f;
                    enemy.Knockback(away.normalized * 3f);
                    hits++;
                }
                else if (identity.TryGetComponent<Rigidbody>(out var rb) && identity.GetComponent<ProtoBox>() != null)
                {
                    rb.AddExplosionForce(ActionRules.ExplosionForce, point, ActionRules.ExplosionRadius, 1.5f, ForceMode.VelocityChange);
                    hits++;
                }
            }

            foreach (var id in enemies)
                if (game.TryGetTarget(id, out var target)) target.TakeDamage(new DamageInfo(ActionRules.ExplosionDamage));

            game.ExplosionTargets += hits;
            RpcExplosion(point, hits);
        }

        [Server]
        void SpawnBox(Vector3 point)
        {
            var go = Instantiate(boxPrefab, point + Vector3.up * 3f, Quaternion.Euler(0f, Random.Range(0f, 90f), 0f));
            NetworkServer.Spawn(go);
        }

        // ---------- 전원에게 ----------

        [ClientRpc]
        void RpcEvent(string sender, uint senderNetId, double sentLocalTime)
        {
            ProtoDemoUI.CountReceived(ActionType.Event);
            ProtoDemoUI.AddEvent($"[이벤트] {sender}");
            ProtoFx.Flash(transform.position + Vector3.up * 3f, 0.6f, new Color(0.6f, 0.4f, 1f), 0.6f);
        }

        [ClientRpc]
        void RpcExplosion(Vector3 point, int hits)
        {
            ProtoDemoUI.CountReceived(ActionType.Explosion);
            ProtoFx.Flash(point + Vector3.up * 0.05f, ActionRules.ExplosionRadius, new Color(1f, 0.3f, 0.1f), 0.5f, disk: true);
        }

        [TargetRpc]
        void TargetAck(NetworkConnectionToClient _, ActionType type, double sentLocalTime, string result)
        {
            var i = (int)type;
            LastAckMs[i] = (float)((NetworkTime.localTime - sentLocalTime) * 1000.0);
            LastResult[i] = result;
            ProtoDemoUI.CountAck(type, result == "ok");
        }
    }
}
