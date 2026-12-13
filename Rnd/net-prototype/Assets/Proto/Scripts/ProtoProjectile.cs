using Game.Core;
using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 서버 물리 투사체. 서버에서만 Rigidbody가 시뮬레이션되고 클라이언트는 위치만 받는다 (프리팹은 isKinematic).
    /// 충돌은 서버의 OnCollisionEnter에서만 처리하고, 결과를 RpcImpact로 모두에게 알린다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ProtoProjectile : NetworkBehaviour
    {
        [SyncVar] public uint ownerNetId;
        float dieAt;
        bool done;

        public override void OnStartServer()
        {
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // 빠른 물체가 얇은 벽을 뚫지 않게
            dieAt = Time.time + ActionRules.ProjectileLife;
        }

        [ServerCallback]
        void Update()
        {
            if (!done && Time.time >= dieAt) Finish(transform.position, "시간 초과", 0);
        }

        [ServerCallback]
        void OnCollisionEnter(Collision collision)
        {
            if (done) return;
            var identity = collision.collider.GetComponentInParent<NetworkIdentity>();
            if (identity != null && identity.netId == ownerNetId) return; // 쏜 사람 몸은 무시

            var what = "벽·바닥";
            var game = ProtoServerGame.Instance;
            if (identity != null && identity.GetComponent<ProtoEnemy>() != null && game.TryGetTarget(identity.netId, out var target))
            {
                target.TakeDamage(new DamageInfo(ActionRules.ProjectileDamage));
                what = "적";
                game.ProjectileHitsEnemy++;
            }
            else if (identity != null && identity.GetComponent<ProtoBox>() != null) what = "상자";
            else if (identity != null && identity.GetComponent<ProtoPlayer>() != null) what = "플레이어";

            game.CollisionEvents++;
            Finish(collision.GetContact(0).point, what, 1);
        }

        [Server]
        void Finish(Vector3 point, string what, int hit)
        {
            done = true;
            RpcImpact(point, what, hit);
            NetworkServer.Destroy(gameObject);
        }

        [ClientRpc]
        void RpcImpact(Vector3 point, string what, int hit)
        {
            ProtoFx.Flash(point, hit > 0 ? 0.8f : 0.4f, hit > 0 ? new Color(1f, 0.6f, 0.1f) : Color.gray);
            ProtoDemoUI.CountReceived(ActionType.Projectile);
        }
    }
}
