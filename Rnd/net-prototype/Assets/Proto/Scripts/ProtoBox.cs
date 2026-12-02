using Game.Core;
using Mirror;
using UnityEngine;

namespace Proto
{

    /// <summary>서버 물리 상자. 투사체, 폭발, 다른 상자와 부딪히며 위치·회전이 동기화된다. 발판 트리거도 누른다.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ProtoBox : NetworkBehaviour
    {
        public static int ServerCount;

        public override void OnStartServer()
        {
            GetComponent<Rigidbody>().isKinematic = false;
            ServerCount++;
        }

        public override void OnStopServer() => ServerCount--;

        [ServerCallback]
        void OnCollisionEnter(Collision collision)
        {
            if (collision.relativeVelocity.magnitude > 2f && ProtoServerGame.Instance != null)
                ProtoServerGame.Instance.CollisionEvents++;
        }

        [ServerCallback]
        void Update()
        {
            if (transform.position.y < -10f) NetworkServer.Destroy(gameObject); // 맵 밖으로 떨어짐
        }
    }
}
