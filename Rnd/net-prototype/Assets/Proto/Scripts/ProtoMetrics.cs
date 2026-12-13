using System;
using Mirror;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 5초마다 측정값을 로그로 남긴다.
    /// 서버: 프레임 시간, 인원, 적 수, 접속자당 송신량, 명중 요청 결과, 이동 위반, 메모리
    /// 클라이언트: RTT, 수신량, 명중 응답 지연, 거절 수
    /// </summary>
    public class ProtoMetrics : MonoBehaviour
    {
        const float Interval = 5f;

        long serverSent, serverRecv, clientSent, clientRecv;
        float windowStart;
        double frameSum, frameMax;
        int frames;

        // 전체 구간 요약
        double worstFrameMs, sumFrameMs;
        int sumFrames;
        bool wasServer;
        double peakSendPerConn;

        void OnEnable()
        {
            var t = Transport.active;
            if (t == null) return;
            t.OnServerDataSent += (_, data, __) => serverSent += data.Count;
            t.OnServerDataReceived += (_, data, __) => serverRecv += data.Count;
            t.OnClientDataSent += (data, _) => clientSent += data.Count;
            t.OnClientDataReceived += (data, _) => clientRecv += data.Count;
            windowStart = Time.realtimeSinceStartup;
        }

        void Update()
        {
            var ms = Time.unscaledDeltaTime * 1000.0;
            frameSum += ms;
            frames++;
            if (ms > frameMax) frameMax = ms;

            var now = Time.realtimeSinceStartup;
            var span = now - windowStart;
            if (span < Interval) return;

            if (NetworkServer.active) wasServer = true;
            if (NetworkServer.active) LogServer(span);
            if (NetworkClient.active && !NetworkServer.active) LogClient(span);

            // 처음 10초는 시작 비용(NavMesh 굽기 등)이라 요약에서 뺀다
            if (Time.realtimeSinceStartup > 10f)
            {
                sumFrameMs += frameSum;
                sumFrames += frames;
                if (frameMax > worstFrameMs) worstFrameMs = frameMax;
            }

            serverSent = serverRecv = clientSent = clientRecv = 0;
            frameSum = frameMax = 0;
            frames = 0;
            windowStart = now;
        }

        void LogServer(float span)
        {
            var conns = Math.Max(1, NetworkServer.connections.Count);
            var enemies = CountEnemies(NetworkServer.spawned.Values);
            var sendPerConn = serverSent / span / conns / 1024.0;
            if (Time.realtimeSinceStartup > 10f && sendPerConn > peakSendPerConn) peakSendPerConn = sendPerConn;
            var g = ProtoServerGame.Instance;
            var mem = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            ProtoLog.Write(
                $"SERVER frame_avg={frameSum / frames:0.0}ms frame_max={frameMax:0.0}ms players={NetworkServer.connections.Count} " +
                $"enemies={enemies} send_per_conn={sendPerConn:0.0}KB/s recv={serverRecv / span / 1024.0:0.0}KB/s " +
                $"hits={Format(g)} move_violations={g?.MoveViolations} self_hits={g?.SelfHitReports} killed={g?.EnemiesKilled} mem={mem}MB");
            if (g != null)
                ProtoLog.Write($"ACTIONS server accepted={Join(g.ActionAccepted)} rejected={Join(g.ActionRejected)} " +
                               $"projectile_hit_enemy={g.ProjectileHitsEnemy} collisions={g.CollisionEvents} triggers={g.TriggerEvents} " +
                               $"explosion_targets={g.ExplosionTargets} boxes={ProtoBox.ServerCount} door_open={(ProtoPlate.Instance != null && ProtoPlate.Instance.pressed)}");
            if (g != null)
                ProtoLog.Write($"ENEMY server attacks={g.EnemyAttacks} hits={g.EnemyAttackHits} dodged={g.EnemyAttackDodged} " +
                               $"body_checks={g.BodyChecks} overlaps={g.BodyOverlaps} corrections={g.BodyCorrections}");
        }

        void LogClient(float span)
        {
            var me = ProtoPlayer.Local;
            var ack = me != null && me.HitAckCount > 0 ? me.HitAckSum / me.HitAckCount * 1000.0 : 0;
            var icicle = ProtoIcicle.Instance;
            ProtoLog.Write(
                $"CLIENT rtt={NetworkTime.rtt * 1000:0}ms recv={clientRecv / span / 1024.0:0.0}KB/s send={clientSent / span / 1024.0:0.0}KB/s " +
                $"fps={frames / span:0} enemies_seen={CountEnemies(NetworkClient.spawned.Values)} hit_ack={ack:0}ms " +
                $"hits_rejected={me?.HitsRejected} hp={me?.health} ult={me?.ultGauge} " +
                $"icicle_changes={icicle?.StateChangesSeen} icicle_falls={icicle?.FallsSeen}");
            ProtoLog.Write($"ACTIONS client ok={Join(ProtoDemoUI.AckOk)} rejected={Join(ProtoDemoUI.AckRejected)} received={Join(ProtoDemoUI.Received)} " +
                           $"last_ack_ms={string.Join("/", System.Array.ConvertAll(ProtoPlayerActions.LastAckMs, v => v.ToString("0")))}");
            if (me != null)
                ProtoLog.Write($"ENEMY client windups={me.EnemyWindupsSeen} hits_taken={me.EnemyHitsTaken} dodged={me.EnemyDodges} " +
                               $"knockbacks={me.KnockbacksApplied} corrections={me.CorrectionsApplied} local_push_frames={me.LocalPushFrames} hp={me.health} downed={me.downed}");
            if (me != null) { me.HitAckSum = 0; me.HitAckCount = 0; }
        }

        void OnApplicationQuit()
        {
            // NetworkManager가 먼저 서버를 멈출 수 있어 active 대신 서버였는지로 판단한다
            if (!wasServer) return;
            var g = ProtoServerGame.Instance;
            ProtoLog.Write($"SUMMARY frame_avg={(sumFrames > 0 ? sumFrameMs / sumFrames : 0):0.0}ms frame_worst={worstFrameMs:0.0}ms " +
                           $"peak_send_per_conn={peakSendPerConn:0.0}KB/s hits={Format(g)} move_violations={g?.MoveViolations} " +
                           $"self_hits={g?.SelfHitReports} killed={g?.EnemiesKilled}");
        }

        static int CountEnemies(System.Collections.Generic.IEnumerable<NetworkIdentity> ids)
        {
            var n = 0;
            foreach (var id in ids)
                if (id != null && id.GetComponent<ProtoEnemy>() != null) n++;
            return n;
        }

        // 순서: 이벤트/투사체/폭발/상자
        static string Join(int[] values) => string.Join("/", values);

        static string Format(ProtoServerGame g)
        {
            if (g == null) return "-";
            var r = g.HitResults;
            return $"ok:{r[0]}/noTarget:{r[1]}/dead:{r[2]}/shooterDead:{r[3]}/rate:{r[4]}/range:{r[5]}/weapon:{r[6]}";
        }
    }
}
