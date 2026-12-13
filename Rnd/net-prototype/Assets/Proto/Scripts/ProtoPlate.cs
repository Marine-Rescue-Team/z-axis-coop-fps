using Game.Core;
using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 트리거 발판과 문. 플레이어(키네마틱 Rigidbody)나 상자가 올라가면 서버의 OnTriggerEnter가 감지해 문을 연다.
    /// 문은 NavMeshObstacle(carve)이라 열리고 닫힐 때 적의 길이 바뀐다.
    /// </summary>
    public class ProtoPlate : NetworkBehaviour
    {
        [SyncVar(hook = nameof(OnPressedChanged))] public bool pressed;
        [SyncVar] public int occupants;

        public Transform door;
        public Renderer plateRenderer;

        public static ProtoPlate Instance { get; private set; }
        void Awake() => Instance = this;

        [ServerCallback]
        void OnTriggerEnter(Collider other)
        {
            if (!IsPresser(other)) return;
            occupants++;
            pressed = occupants > 0;
            ProtoServerGame.Instance.TriggerEvents++;
        }

        [ServerCallback]
        void OnTriggerExit(Collider other)
        {
            if (!IsPresser(other)) return;
            occupants = Mathf.Max(0, occupants - 1);
            pressed = occupants > 0;
            ProtoServerGame.Instance.TriggerEvents++;
        }

        static bool IsPresser(Collider c) => c.GetComponentInParent<ProtoPlayer>() != null || c.GetComponentInParent<ProtoBox>() != null;

        void Update()
        {
            // 문: 눌리면 바닥 아래로 내려간다 (서버와 클라이언트가 같은 SyncVar로 같은 위치를 계산)
            if (door == null) return;
            var target = pressed ? -1.6f : 1.5f;
            var p = door.localPosition;
            p.y = Mathf.MoveTowards(p.y, target, 6f * Time.deltaTime);
            door.localPosition = p;
        }

        void OnPressedChanged(bool _, bool next)
        {
            if (plateRenderer != null) ProtoWorld.Paint(plateRenderer.gameObject, next ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.2f));
            ProtoDemoUI.AddEvent(next ? "발판 눌림 → 문 열림" : "발판 비움 → 문 닫힘");
        }
    }
}
