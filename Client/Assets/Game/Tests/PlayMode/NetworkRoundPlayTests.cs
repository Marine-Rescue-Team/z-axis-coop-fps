using System;
using System.Collections;
using System.Linq;
using Game.Core;
using Game.Hud;
using Game.MatchFlow;
using Game.Net;
using Game.Runtime;
using kcp2k;
using Mirror;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 라운드와 웨이브 동기화(#329)를 실제 Mirror 연결, MatchSync 프리팹, 한 판 씬(Match.unity)의 서버 판으로 확인한다.
    /// 한 프로세스에서 서버의 판도 MatchViews를 채우므로, 클라의 표시는 받은 RoundSync로 직접 만든 HudReadout으로 본다.
    /// 안내 시간은 실제 시계(NetworkTime)로 재므로 프레임 시간을 고정하지 않는다.
    /// </summary>
    public class NetworkRoundPlayTests : PlayTestFixture
    {
        private const ushort Port = 17794;
        private const uint PlayerAssetId = 329;

        private MatchRunner runner;
        private MatchSync server;
        private RoundSync client;

        [UnityTest]
        public IEnumerator Client_ShowsTheServersRoundsAndAnnouncements()
        {
            yield return StartServer();
            yield return Connect();

            // 대기 중에는 아무것도 보이지 않는다.
            Assert.That(MatchViews.Rounds, Is.SameAs(client));
            Assert.That(MatchViews.Waves, Is.SameAs(client));
            Assert.That(Read().Round.Visible, Is.False);
            Assert.That(Read().Wave.Visible, Is.False);

            runner.StartMatch();
            yield return WaitForRound(1, HudRoundAnnouncement.Start);
            var shownAt = Time.realtimeSinceStartupAsDouble;
            yield return WaitForRound(1, HudRoundAnnouncement.None);
            Assert.That(Time.realtimeSinceStartupAsDouble - shownAt, Is.EqualTo(2d).Within(0.3d), "시작 안내는 2초");

            Assert.That(runner.Rounds.SkipSection(), Is.True);
            yield return WaitFor(() => client.Section == RoundSection.Boss);
            AssertSame();
            Assert.That(Read().Round.Announcement, Is.EqualTo(HudRoundAnnouncement.None));

            Assert.That(runner.Rounds.SkipSection(), Is.True);
            yield return WaitForRound(1, HudRoundAnnouncement.End);

            // 전환이 끝나면 라운드와 웨이브가 함께 바뀐다.
            yield return WaitForRound(2, HudRoundAnnouncement.Start);

            // 패배하면 안내를 지우고 번호는 남긴다. 재시작하면 1라운드의 시작 안내부터 다시 나온다.
            runner.Current.Base.TakeDamage(new DamageInfo(runner.Current.Base.CurrentDurability, DamageKind.NormalAttack));
            yield return WaitForRound(2, HudRoundAnnouncement.None);
            runner.RequestRestart();
            yield return WaitForRound(1, HudRoundAnnouncement.Start);

            // 최종전의 보스 구간이 끝나면 안내 없이 번호만 남는다.
            while (runner.Rounds.Section != RoundSection.Cleared)
            {
                runner.Rounds.SkipSection();
            }

            yield return WaitForRound(runner.Rounds.RoundCount, HudRoundAnnouncement.None);
            Assert.That(client.Section, Is.EqualTo(RoundSection.Cleared));
        }

        [UnityTest]
        public IEnumerator JoinLate_AndRejoin_ReceivesTheStateWithoutTheOldAnnouncement()
        {
            yield return StartServer();
            runner.StartMatch();
            yield return new WaitForSecondsRealtime(2.2f);

            for (var i = 0; i < 2; i++)
            {
                yield return Connect();
                AssertSame();
                Assert.That(Read().Round.Number, Is.EqualTo(1));
                for (var frame = 0; frame < 20; frame++)
                {
                    Assert.That(Read().Round.Announcement, Is.EqualTo(HudRoundAnnouncement.None));
                    yield return null;
                }

                // 나가면 자기가 넣은 뷰만 비운다.
                var other = new CoreWaveView(runner.Rounds.Waves);
                MatchViews.Rounds = client;
                MatchViews.Waves = other;
                NetworkClient.Disconnect();
                NetworkClient.Shutdown();
                yield return WaitFor(() => client == null);
                Assert.That(MatchViews.Rounds, Is.Null);
                Assert.That(MatchViews.Waves, Is.SameAs(other));
            }
        }

        public override void TearDown()
        {
            NetworkClient.Disconnect();
            NetworkClient.Shutdown();
            NetworkServer.Shutdown();
            Transport.active = null;
            base.TearDown();
        }

        private IEnumerator StartServer()
        {
            SceneManager.sceneLoaded += Prepare;
            yield return LoadScene("Assets/Game/Scenes/Match/Match.unity");
            SceneManager.sceneLoaded -= Prepare;
            Time.captureDeltaTime = 0f;

            runner = Object.FindAnyObjectByType<MatchRunner>();
            runner.OpenMatch();
            runner.AddPlayer();

            var transport = new GameObject("Transport").AddComponent<KcpTransport>();
            transport.port = Port;
            Transport.active = transport;
            NetworkServer.Listen(4);
            NetworkServer.OnConnectedEvent = conn => conn.isAuthenticated = true;
            // Mirror는 캐릭터가 있는 연결에만 씬의 오브젝트를 보낸다.
            NetworkServer.ReplaceHandler<ReadyMessage>((conn, _) =>
            {
                NetworkServer.SetClientReady(conn);
                NetworkServer.AddPlayerForConnection(conn, new GameObject("Player", typeof(NetworkIdentity)), PlayerAssetId);
            });

            // 서버와 클라의 MatchSync는 맵이 없는 테스트 씬에 두어 거점과 상자는 맞추지 않는다.
            var prefab = LoadPrefab("Assets/Game/Prefabs/Net/MatchSync.prefab");
            server = Object.Instantiate(prefab).GetComponent<MatchSync>();
            NetworkServer.Spawn(server.gameObject);
            // 적은 보내지 않는다. 한 프로세스라 클라의 적이 서버의 판 씬에 섞인다.
            server.GetComponent<EnemySync>().OnStopServer();
        }

        private static void Prepare(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var item in root.GetComponentsInChildren<MatchRunner>(true))
                {
                    item.AutoStart = false;
                }
            }
        }

        private IEnumerator Connect()
        {
            NetworkClient.RegisterSpawnHandler(PlayerAssetId, _ => new GameObject("Player", typeof(NetworkIdentity)), Object.Destroy);
            NetworkClient.RegisterPrefab(LoadPrefab("Assets/Game/Prefabs/Net/MatchSync.prefab"));
            NetworkClient.OnConnectedEvent = () =>
            {
                NetworkClient.connection.isAuthenticated = true;
                NetworkClient.Ready();
            };
            NetworkClient.Connect("127.0.0.1");
            yield return WaitFor(() => FindClient() != null);
            client = FindClient();
        }

        private RoundSync FindClient()
        {
            return Object.FindObjectsByType<RoundSync>(FindObjectsSortMode.None)
                .FirstOrDefault(sync => sync.gameObject != server.gameObject && sync.netId != 0);
        }

        // 서버에서 RoomMatchServer가 하는 일(판 상태 보내기)을 함께 하며, 클라의 HUD가 그 라운드와 안내를 보일 때까지 기다린다.
        private IEnumerator WaitForRound(int number, HudRoundAnnouncement announcement)
        {
            yield return WaitFor(() =>
            {
                server.Set(runner.Current.State, runner.Current.EndReason, 1, 0);
                return Read().Round.Visible && Read().Round.Number == number && Read().Round.Announcement == announcement;
            });
            AssertSame();
        }

        private HudReadout Read()
        {
            return HudReadout.From(null, null, client, client, client.GetComponent<MatchSync>());
        }

        private void AssertSame()
        {
            var rounds = runner.Rounds;
            Assert.That((client.Round, client.RoundCount, client.Section),
                Is.EqualTo((rounds.Round, rounds.RoundCount, rounds.Section)));
            Assert.That((client.WaveCount, client.Cycle), Is.EqualTo((rounds.Waves.WaveCount, rounds.Waves.Cycle)));
            // 웨이브는 이번 프레임에 막 시작했을 수 있다.
            Assert.That(client.CurrentWave, Is.EqualTo(rounds.Waves.CurrentWave).Or.EqualTo(rounds.Waves.CurrentWave - 1));
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + 10f;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True);
        }
    }
}
