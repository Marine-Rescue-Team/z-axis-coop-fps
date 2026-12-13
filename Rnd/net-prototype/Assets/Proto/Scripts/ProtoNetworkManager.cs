using kcp2k;
using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 서버는 전용 서버(-mode server)만 쓴다. 클라이언트는 인자 없이 실행하면 접속 화면(ProtoDemoUI)이 나온다.
    /// 서버(또는 호스트)가 시작되면 맵, NavMesh, 적, 고드름을 만든다.
    /// </summary>
    public class ProtoNetworkManager : NetworkManager
    {
        public GameObject enemyPrefab;
        public GameObject iciclePrefab;
        public GameObject platePrefab;
        public Material worldMaterial;

        float quitAt = -1f;

        public override void Awake()
        {
            ProtoArgs.Parse();

            var kcp = GetComponent<KcpTransport>();
            kcp.Port = ProtoArgs.Port;
            transport = kcp;

            if (ProtoArgs.LatencyMs > 0f)
            {
                // 지연 시뮬레이션: 한쪽에만 걸어도 왕복에 반영된다. 클라이언트에만 건다.
                // LatencySimulation.Awake는 wrap이 없으면 예외를 던지므로, 비활성 오브젝트에 붙여 wrap을 먼저 채운다
                var holder = new GameObject("LatencySimulation");
                holder.SetActive(false);
                holder.transform.SetParent(transform);
                var sim = holder.AddComponent<LatencySimulation>();
                sim.wrap = kcp;
                sim.latency = ProtoArgs.LatencyMs / 2f; // 보내기 쪽만 지연 → 왕복 ≈ latency
                sim.jitter = 0.02f;
                sim.unreliableLoss = 1f;
                holder.SetActive(true);
                transport = sim;
            }

            sendRate = 30;
            networkAddress = ProtoArgs.Address;
            base.Awake();
        }

        public override void Start()
        {
            base.Start();
            gameObject.AddComponent<ProtoMetrics>();

            Application.targetFrameRate = Application.isBatchMode ? 30 : 60;
            if (ProtoArgs.Duration > 0f) quitAt = Time.realtimeSinceStartup + ProtoArgs.Duration;

            switch (ProtoArgs.Mode)
            {
                case "server": StartServer(); break;
                case "host": ProtoLog.Write("host 모드는 쓰지 않습니다. 서버는 전용 서버(-mode server)로 실행합니다."); break;
                case "client": StartClient(); break;
            }

            // 화면 있는 실행(클라이언트)에는 접속·상태 화면을 붙인다
            if (!Application.isBatchMode && ProtoArgs.Mode != "server")
            {
                gameObject.AddComponent<ProtoDemoUI>();
                if (Camera.main != null) Camera.main.gameObject.AddComponent<ProtoCamera>();
            }

            ProtoLog.Write($"START mode={ProtoArgs.Mode} port={ProtoArgs.Port} latency={ProtoArgs.LatencyMs} bot={ProtoArgs.Bot} enemies={ProtoArgs.Enemies}");
        }

        public override void Update()
        {
            base.Update();
            if (ProtoArgs.ShotAt > 0f && Time.realtimeSinceStartup >= ProtoArgs.ShotAt)
            {
                ProtoArgs.ShotAt = 0f;
                ScreenCapture.CaptureScreenshot(ProtoArgs.ShotPath);
                ProtoLog.Write($"SHOT {ProtoArgs.ShotPath}");
            }

            if (quitAt > 0f && Time.realtimeSinceStartup >= quitAt)
            {
                quitAt = -1f;
                Application.Quit();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }
        }

        public override void OnStartServer()
        {
            ProtoServerGame.Start();
            ProtoWorld.Build(bakeNavMesh: true, worldMaterial);
            gameObject.AddComponent<ProtoEnemySpawner>().Init(enemyPrefab, ProtoArgs.Enemies);

            var icicle = Instantiate(iciclePrefab, ProtoWorld.IciclePosition + Vector3.up * 3f, Quaternion.identity);
            NetworkServer.Spawn(icicle);

            // 트리거 발판과 문 (봇이 도는 원 위에 발판이 있다)
            NetworkServer.Spawn(Instantiate(platePrefab, new Vector3(4f, 0f, 8f), Quaternion.identity));
        }

        public override void OnStopServer() => ProtoServerGame.Stop();

        public override void OnStartClient()
        {
            ProtoWorld.Build(bakeNavMesh: false, worldMaterial);
        }

        public override void OnServerAddPlayer(NetworkConnectionToClient conn)
        {
            var pos = ProtoWorld.RevivePoint + new Vector3(numPlayers * 2f, 0f, 0f);
            var player = Instantiate(playerPrefab, pos, Quaternion.identity);
            player.name = $"Player [conn={conn.connectionId}]";
            NetworkServer.AddPlayerForConnection(conn, player);
            ProtoLog.Write($"JOIN conn={conn.connectionId} address={conn.address} players={numPlayers}");
        }

        public override void OnClientConnect()
        {
            base.OnClientConnect();
            ProtoDemoUI.AddEvent($"서버 접속 성공 ({networkAddress}:{ProtoArgs.Port})");
        }

        public override void OnClientDisconnect()
        {
            ProtoDemoUI.AddEvent("서버와 연결이 끊겼습니다");
        }

        public override void OnClientError(TransportError error, string reason)
        {
            ProtoDemoUI.AddEvent($"연결 오류: {error}");
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            base.OnServerDisconnect(conn);
            ProtoLog.Write($"LEAVE conn={conn.connectionId} players={numPlayers}");
        }
    }

    /// <summary>서버 전용. 적 수를 목표치로 유지한다 (죽으면 입구에서 다시 나온다).</summary>
    public class ProtoEnemySpawner : MonoBehaviour
    {
        GameObject prefab;
        int target;
        float next;

        public void Init(GameObject enemyPrefab, int count)
        {
            prefab = enemyPrefab;
            target = count;
        }

        void Update()
        {
            if (!NetworkServer.active || Time.time < next) return;
            next = Time.time + 0.2f;

            var alive = ProtoServerGame.Instance.Registry.CountAlive(Game.Core.Team.Enemy);
            for (var i = alive; i < target && i < alive + 5; i++) // 한 번에 최대 5마리
            {
                var entrance = ProtoWorld.Entrances[Random.Range(0, ProtoWorld.Entrances.Length)];
                var offset = new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
                var enemy = Instantiate(prefab, entrance + offset, Quaternion.identity);
                NetworkServer.Spawn(enemy);
            }
        }
    }
}
