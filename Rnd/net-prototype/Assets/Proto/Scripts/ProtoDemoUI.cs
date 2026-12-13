using System.Collections.Generic;
using kcp2k;
using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 시연용 클라이언트 화면. 핵심은 서버 접속과 동시 접속 확인이다.
    /// - 접속 전: 서버 IP, 포트, 이름을 넣고 [접속]
    /// - 접속 후: 연결 상태, RTT, 접속자 목록(이름·핑), 접속/퇴장 기록, 머리 위 이름표
    /// 서버는 전용 서버만 쓴다 (클라이언트가 방을 여는 Host 모드 없음).
    /// </summary>
    public class ProtoDemoUI : MonoBehaviour
    {
        const int MaxEvents = 6;
        static readonly List<string> events = new List<string>();

        string address;
        string port;
        string playerName;
        GUIStyle box, title, label, small, nameTag;

        // 액션 테스트 집계 (이 클라이언트 기준)
        public static readonly int[] Received = new int[ActionRules.Count]; // 방송(Rpc) 받은 수
        public static readonly int[] AckOk = new int[ActionRules.Count];
        public static readonly int[] AckRejected = new int[ActionRules.Count];

        public static void CountReceived(ActionType type) => Received[(int)type]++;

        public static void CountAck(ActionType type, bool ok)
        {
            if (ok) AckOk[(int)type]++;
            else AckRejected[(int)type]++;
        }

        public static void AddEvent(string message)
        {
            if (Application.isBatchMode) return;
            events.Add($"{System.DateTime.Now:HH:mm:ss}  {message}");
            if (events.Count > MaxEvents) events.RemoveAt(0);
        }

        void Awake()
        {
            address = ProtoArgs.Address;
            port = ProtoArgs.Port.ToString();
            playerName = string.IsNullOrEmpty(ProtoArgs.PlayerName) ? $"Player{Random.Range(100, 999)}" : ProtoArgs.PlayerName;
        }

        void Styles()
        {
            if (box != null) return;
            box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(12, 12, 10, 10), alignment = TextAnchor.UpperLeft };
            title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            label = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            nameTag = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        void OnGUI()
        {
            Styles();
            // 기준 해상도 960x540에 맞춰 크기를 키운다
            var scale = Screen.height / 540f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var w = Screen.width / scale;

            if (!NetworkClient.active) DrawConnect(w);
            else
            {
                DrawOnline();
                if (NetworkClient.isConnected) DrawActions(w);
            }

            DrawEvents();
            DrawNameTags(scale);
        }

        void DrawConnect(float w)
        {
            GUILayout.BeginArea(new Rect(w / 2f - 180f, 120f, 360f, 260f), box);
            GUILayout.Label("네트워크 R&D 클라이언트", title);
            GUILayout.Space(8);
            address = Field("서버 IP", address);
            port = Field("포트", port);
            playerName = Field("이름", playerName);
            GUILayout.Space(10);
            if (GUILayout.Button("접속", GUILayout.Height(36))) Connect();
            GUILayout.Label("서버 PC에서 start-server.bat을 먼저 실행하세요.", small);
            GUILayout.EndArea();
        }

        string Field(string name, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, label, GUILayout.Width(70));
            value = GUILayout.TextField(value, GUILayout.Height(24));
            GUILayout.EndHorizontal();
            return value;
        }

        void Connect()
        {
            if (!ushort.TryParse(port, out var p))
            {
                AddEvent("포트는 숫자여야 합니다");
                return;
            }

            ProtoArgs.Port = p;
            ProtoArgs.PlayerName = playerName;
            var manager = (ProtoNetworkManager)NetworkManager.singleton;
            manager.GetComponent<KcpTransport>().Port = p;
            manager.networkAddress = address.Trim();
            AddEvent($"{manager.networkAddress}:{p} 접속 시도");
            manager.StartClient();
        }

        void DrawOnline()
        {
            GUILayout.BeginArea(new Rect(10f, 10f, 330f, 385f), box);

            var connected = NetworkClient.isConnected;
            var state = connected ? "<color=#4ade80>연결됨</color>" : "<color=#facc15>접속 중...</color>";
            label.richText = true;
            GUILayout.Label($"{state}  {NetworkManager.singleton.networkAddress}:{ProtoArgs.Port}", label);
            if (connected) GUILayout.Label($"내 RTT  {NetworkTime.rtt * 1000:0} ms", label);

            GUILayout.Space(6);
            GUILayout.Label($"접속자 {ProtoPlayer.All.Count}명", title);
            foreach (var p in ProtoPlayer.All)
            {
                if (p == null) continue;
                var me = p.isLocalPlayer ? " (나)" : "";
                var status = p.downed ? "쓰러짐" : $"HP {p.health}";
                GUILayout.Label($"• {p.DisplayName}{me}   {p.pingMs} ms   {status}", label);
            }

            GUILayout.Space(6);
            var icicle = ProtoIcicle.Instance;
            GUILayout.Label($"적 {CountEnemies()}마리 · 고드름 {(icicle != null ? icicle.state.ToString() : "-")}", small);
            var local = ProtoPlayer.Local;
            if (local != null) GUILayout.Label($"사격: 발사 {local.ShotsFired} · 서버 인정 {local.ShotsAccepted} · 거절 {local.HitsRejected}", small);
            if (local != null) GUILayout.Label($"적 공격: 명중 {local.EnemyHitsTaken} · 회피 {local.EnemyDodges} · 서버 위치 보정 {local.CorrectionsApplied}", small);
            GUILayout.Label($"시점 {ProtoCamera.ModeName} (V 전환) · WASD 이동 · 왼쪽 클릭 사격 · 1~4 액션", small);

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(connected ? "연결 끊기" : "취소", GUILayout.Height(30)))
                NetworkManager.singleton.StopClient();
            GUILayout.EndArea();
        }

        void DrawActions(float w)
        {
            GUILayout.BeginArea(new Rect(w - 400f, 10f, 390f, 250f), box);
            GUILayout.Label("액션·물리 테스트", title);
            GUILayout.Label("키   액션          성공/거절   방송 수신   왕복", small);
            for (var i = 0; i < ActionRules.Count; i++)
            {
                var result = ProtoPlayerActions.LastResult[i];
                var last = string.IsNullOrEmpty(result) ? "-" : result == "ok" ? $"{ProtoPlayerActions.LastAckMs[i]:0} ms" : result;
                var received = i == (int)ActionType.SpawnBox ? "-" : Received[i].ToString();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"{i + 1}", GUILayout.Width(28)) && ProtoPlayer.Local != null)
                    ProtoPlayer.Local.GetComponent<ProtoPlayerActions>().Request((ActionType)i);
                GUILayout.Label($"{ActionRules.Names[i],-8}  {AckOk[i]}/{AckRejected[i]}    {received}    {last}", label);
                GUILayout.EndHorizontal();
            }

            var plate = ProtoPlate.Instance;
            GUILayout.Space(4);
            GUILayout.Label(plate == null ? "발판: -" : $"발판: {(plate.pressed ? "눌림 → 문 열림" : "비어 있음 → 문 닫힘")} (올라간 수 {plate.occupants})", small);
            GUILayout.Label("마우스가 가리키는 바닥 지점에 실행합니다.", small);
            GUILayout.EndArea();
        }

        void DrawEvents()
        {
            if (events.Count == 0) return;
            var h = Screen.height / (Screen.height / 540f);
            GUILayout.BeginArea(new Rect(10f, h - 20f - events.Count * 20f, 420f, events.Count * 20f + 14f), box);
            foreach (var e in events) GUILayout.Label(e, small);
            GUILayout.EndArea();
        }

        void DrawNameTags(float scale)
        {
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var p in ProtoPlayer.All)
            {
                if (p == null) continue;
                var screen = cam.WorldToScreenPoint(p.transform.position + Vector3.up * 2.4f);
                if (screen.z < 0f) continue;
                var x = screen.x / scale;
                var y = (Screen.height - screen.y) / scale;
                nameTag.normal.textColor = p.isLocalPlayer ? new Color(0.3f, 1f, 0.5f) : Color.white;
                GUI.Label(new Rect(x - 80f, y - 12f, 160f, 24f), p.DisplayName, nameTag);
            }
        }

        static int CountEnemies()
        {
            var n = 0;
            foreach (var id in NetworkClient.spawned.Values)
                if (id != null && id.GetComponent<ProtoEnemy>() != null) n++;
            return n;
        }
    }
}
