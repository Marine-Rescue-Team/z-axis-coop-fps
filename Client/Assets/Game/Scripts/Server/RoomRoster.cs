using System.Collections.Generic;
using Game.Core;
using Game.Net;
using Game.Shared;

namespace Game.Server
{
    /// <summary>
    /// 방에 누가 있고 누가 방장인지, 방을 언제 끝낼지 정하는 규칙. 네트워크와 Unity를 모른다. 연결은 번호로만 다룬다.
    /// <list type="bullet">
    /// <item>먼저 들어온 사람이 방장이다. 방장은 바뀌지 않는다.</item>
    /// <item>시작 전에 방장이 나가거나 끊기면 방이 바로 끝난다.</item>
    /// <item>시작한 뒤 방장이 스스로 나가면 바로 끝나고(기획서), 끊기면 <see cref="HostGraceSeconds"/>초 뒤에 끝난다.
    /// 전원이 끊긴 방도 방장이 없는 것이므로 같은 시간 뒤에 끝난다.</item>
    /// </list>
    /// </summary>
    public sealed class RoomRoster
    {
        public const int MaxPlayers = PlayerCountScaling.FullPlayerCount;

        /// <summary>시작한 뒤 방장의 연결이 끊겼을 때 방을 끝내기까지의 초.</summary>
        public const double HostGraceSeconds = 60;

        private readonly HashSet<int> players = new HashSet<int>();
        private int? host;
        private double? hostLostAt;

        /// <summary>지금 들어와 있는 인원.</summary>
        public int Count => players.Count;

        public bool IsHost(int connectionId)
        {
            return host == connectionId;
        }

        /// <summary>입장을 정한다. None이면 들어온 것이다. waiting은 시작 전의 열린 방인지, started는 판이 시작했는지.</summary>
        public RoomNotice Admit(int connectionId, int protocolVersion, bool waiting, bool started)
        {
            if (!ProtocolVersion.IsCompatible(protocolVersion))
            {
                return RoomNotice.VersionMismatch;
            }

            if (started)
            {
                return RoomNotice.AlreadyStarted;
            }

            if (!waiting)
            {
                return RoomNotice.NotReady;
            }

            if (players.Count >= MaxPlayers)
            {
                return RoomNotice.RoomFull;
            }

            players.Add(connectionId);
            host ??= connectionId;
            return RoomNotice.None;
        }

        /// <summary>한 명이 나갔다(intentional) 또는 끊겼다. 방을 바로 끝내야 하면 true.</summary>
        public bool Leave(int connectionId, bool started, bool intentional, double now)
        {
            if (!players.Remove(connectionId) || host != connectionId)
            {
                return false;
            }

            if (!started || intentional)
            {
                return true;
            }

            hostLostAt = now;
            return false;
        }

        /// <summary>끊긴 방장을 기다리는 시간이 끝났는지.</summary>
        public bool IsHostGraceOver(double now)
        {
            return hostLostAt is { } lostAt && now - lostAt >= HostGraceSeconds;
        }

        /// <summary>새 방을 위해 모두 비운다.</summary>
        public void Clear()
        {
            players.Clear();
            host = null;
            hostLostAt = null;
        }
    }
}
