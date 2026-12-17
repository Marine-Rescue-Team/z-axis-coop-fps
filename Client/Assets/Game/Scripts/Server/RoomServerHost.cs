using System;
using Game.Net;
using Game.Shared.Rooms;
using UnityEngine;

namespace Game.Server
{
    /// <summary>
    /// 로비 서버가 띄운 방 서버 프로세스의 시작과 끝을 맡는다.
    /// 실행 인자(<see cref="RoomServerArgs"/>)가 있으면 그 포트로 <see cref="RoomNetworkManager"/>의 서버를 열고,
    /// 로비 서버에 상태를 보고한다(Server/README.md "방 서버가 지킬 것"). <c>-port</c>만 있으면 보고 없이 서버만 연다.
    /// 실행 인자가 없으면 아무것도 하지 않는다(일반 클라, 에디터, 네트워크 없는 시험 씬).
    /// 단, 서버 빌드(UNITY_SERVER, 에디터 제외)는 인자 없이 할 일이 없으므로 사용법을 남기고 끝난다.
    /// </summary>
    [RequireComponent(typeof(RoomNetworkManager))]
    public sealed class RoomServerHost : MonoBehaviour
    {
        /// <summary>실행 인자가 틀렸을 때의 종료 코드.</summary>
        public const int InvalidArgumentsExitCode = 2;

        private RoomNetworkManager network;
        private LobbyStatusReporter reporter;

        /// <summary>이 프로세스가 방 서버로 동작 중이면 그 인자.</summary>
        public RoomServerArgs Args { get; private set; }

        private void Awake()
        {
            network = GetComponent<RoomNetworkManager>();
        }

        private void Start()
        {
            if (!RoomServerArgs.TryParse(Environment.GetCommandLineArgs(), out var args, out var error))
            {
                if (error != null)
                {
                    Debug.LogError("[RoomServer] 실행 인자가 틀려 종료한다: " + error);
                    Application.Quit(InvalidArgumentsExitCode);
                }
#if UNITY_SERVER && !UNITY_EDITOR
                else
                {
                    Debug.LogError("[RoomServer] " + RoomServerArgs.Usage);
                    Application.Quit(InvalidArgumentsExitCode);
                }
#endif

                return;
            }

            Args = args;
            if (!args.IsStandalone)
            {
                reporter = new LobbyStatusReporter(args);
            }

            network.ServerStarted += OnServerStarted;
            network.ServerPlayerCountChanged += OnPlayerCountChanged;
            Debug.Log("[RoomServer] 시작: " + args);
            network.StartRoomServer(args.Port);
        }

        private void OnDestroy()
        {
            if (network != null)
            {
                network.ServerStarted -= OnServerStarted;
                network.ServerPlayerCountChanged -= OnPlayerCountChanged;
            }
        }

        private void Update()
        {
            reporter?.Tick(Time.realtimeSinceStartup);
        }

        private void OnApplicationQuit()
        {
            reporter?.SendEnded();
        }

        private void OnServerStarted()
        {
            // 첫 보고: 서버가 열린 뒤 Waiting, 0명. 로비 서버는 이 보고를 받고 방 만들기 요청에 응답한다.
            reporter?.Set(RoomState.Waiting, network.ServerPlayerCount);
        }

        private void OnPlayerCountChanged(int count)
        {
            reporter?.Set(RoomState.Waiting, count);
        }
    }
}
