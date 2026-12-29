using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Data;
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
    /// 거점과 상자 동기화(#200)를 실제 Mirror 연결과 MatchSync 프리팹으로 확인한다. 한 프로세스에서 서버와 클라의 맵을 씬 두 개로 나눈다.
    /// 클라 쪽 표시는 실제 표시 코드가 듣는 View의 이벤트로 센다.
    /// </summary>
    public class NetworkMapPlayTests
    {
        private const ushort Port = 17793;
        private const uint PlayerAssetId = 200;
        private const string PrefabPath = "Assets/Game/Prefabs/Net/MatchSync.prefab";

        private Scene serverScene;
        private Scene clientScene;
        private GameObject transportObject;
        private MapSync server;
        private readonly List<string> events = new List<string>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            events.Clear();
            serverScene = SceneManager.CreateScene("MapServer");
            clientScene = SceneManager.CreateScene("MapClient");
            CreateMap(serverScene, Vector3.zero);
            CreateMap(clientScene, Vector3.right * 100f);
            transportObject = new GameObject("Transport");
            var transport = transportObject.AddComponent<KcpTransport>();
            transport.port = Port;
            Transport.active = transport;

            NetworkServer.Listen(4);
            NetworkServer.OnConnectedEvent = conn => conn.isAuthenticated = true;
            // Mirror는 캐릭터가 있는 연결에만 씬의 오브젝트를 보낸다.
            NetworkServer.ReplaceHandler<ReadyMessage>((conn, _) =>
            {
                NetworkServer.SetClientReady(conn);
                NetworkServer.AddPlayerForConnection(conn, CreatePlayer(serverScene), PlayerAssetId);
            });
            NetworkClient.RegisterSpawnHandler(PlayerAssetId, _ => CreatePlayer(clientScene), Object.Destroy);
            var prefab = LoadPrefab();
            NetworkClient.RegisterPrefab(prefab, _ =>
            {
                var copy = Object.Instantiate(prefab);
                SceneManager.MoveGameObjectToScene(copy, clientScene);
                return copy;
            }, Object.Destroy);

            LogAssert.Expect(LogType.Error, new Regex("WaveSpawner가 없어"));
            var sync = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(sync, serverScene);
            server = sync.GetComponent<MapSync>();
            NetworkServer.Spawn(sync);
            foreach (var crate in Find<DestructibleLink>(clientScene))
            {
                crate.Bound += link =>
                {
                    events.Add(link.name + " Bound");
                    link.View.Damaged += () => events.Add(link.name + " Damaged");
                    link.View.Broken += () => events.Add(link.name + " Broken");
                };
            }

            Find<GateLink>(clientScene).Single().Bound += link =>
            {
                events.Add("Gate Bound");
                link.View.Damaged += () => events.Add("Gate Damaged");
                link.View.Destroyed += () => events.Add("Gate Destroyed");
            };
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            NetworkClient.Disconnect();
            NetworkClient.Shutdown();
            NetworkServer.Shutdown();
            Transport.active = null;
            Object.DestroyImmediate(transportObject);
            MatchViews.Clear();
            yield return SceneManager.UnloadSceneAsync(serverScene);
            yield return SceneManager.UnloadSceneAsync(clientScene);
        }

        [UnityTest]
        public IEnumerator Changes_ReachTheClient_OnceEach_InOrder()
        {
            yield return Connect();
            StartMatch();
            yield return WaitForSame();
            Assert.That(events, Is.EquivalentTo(new[] { "Gate Bound", "A Bound", "B Bound" }));
            Assert.That(MatchViews.Base.CurrentDurability, Is.EqualTo(1000));

            events.Clear();
            Crate(serverScene, 0).Destructible.TakeDamage(Damage(20));
            Crate(serverScene, 0).Destructible.TakeDamage(Damage(30));
            Crate(serverScene, 1).Destructible.Break();
            ServerGate.TakeDamage(Damage(400));
            yield return WaitForSame();
            Assert.That(events, Is.EqualTo(new[] { "A Damaged", "A Damaged", "A Broken", "B Broken", "Gate Damaged" }));
            Assert.That(Crate(clientScene, 0).GetComponent<Collider>().enabled, Is.False);
            Assert.That(Crate(clientScene, 1).GetComponent<Renderer>().enabled, Is.False);
            Assert.That(MatchViews.Base.CurrentDurability, Is.EqualTo(600));

            // 재생성은 서버가 센다.
            Time.timeScale = 20f;
            yield return WaitFor(() => !Crate(serverScene, 1).Destructible.IsBroken);
            Time.timeScale = 1f;
            yield return WaitForSame();
            Assert.That(Crate(clientScene, 1).GetComponent<Collider>().enabled, Is.True);

            events.Clear();
            ServerGate.TakeDamage(Damage(5000));
            yield return WaitForSame();
            Assert.That(events, Is.EqualTo(new[] { "Gate Damaged", "Gate Destroyed" }));
        }

        [UnityTest]
        public IEnumerator BrokenAndRestarted_InOneFrame_EndsTheSame()
        {
            yield return Connect();
            StartMatch();
            yield return WaitForSame();
            events.Clear();

            var old = Crate(serverScene, 0).Destructible;
            var oldGate = ServerGate;
            Crate(serverScene, 1).Destructible.Break();
            Crate(serverScene, 1).ResetNew();
            StartMatch();
            // 이미 바뀐 옛것에 생긴 일은 보이지 않는다.
            old.TakeDamage(Damage(50));
            oldGate.TakeDamage(Damage(100));
            Crate(serverScene, 1).Destructible.TakeDamage(Damage(10));
            yield return WaitForSame();

            Assert.That(events, Is.EqualTo(new[] { "B Broken", "B Bound", "Gate Bound", "A Bound", "B Bound", "B Damaged" }));
            Assert.That(Crate(clientScene, 1).Destructible.CurrentHealth, Is.EqualTo(40));
            Assert.That(Crate(clientScene, 0).GetComponent<Collider>().enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator JoinLate_AndRejoin_ReceivesTheStateWithoutOldEvents()
        {
            StartMatch();
            Crate(serverScene, 0).Destructible.TakeDamage(Damage(20));
            Crate(serverScene, 1).Destructible.Break();
            ServerGate.TakeDamage(Damage(400));
            yield return Connect();
            yield return WaitForSame();
            Assert.That(events, Is.EquivalentTo(new[] { "Gate Bound", "A Bound", "B Bound" }));
            Assert.That(Crate(clientScene, 1).GetComponent<Collider>().enabled, Is.False);
            Assert.That(MatchViews.Base.CurrentDurability, Is.EqualTo(600));

            // 접속하자마자 이어지는 변화도 그대로 온다.
            events.Clear();
            Crate(serverScene, 0).Destructible.TakeDamage(Damage(30));
            yield return WaitForSame();
            Assert.That(events, Is.EqualTo(new[] { "A Damaged", "A Broken" }));
        }

        [UnityTest]
        public IEnumerator Icicle_ShowsTheSameStateAndTimeOnTheClient()
        {
            var own = Find<IcicleLink>(serverScene).Single();
            var copy = Find<IcicleLink>(clientScene).Single();
            own.Icicle.TurnOn();
            for (var waited = 0f; waited < 1.5f; waited += Time.deltaTime)
            {
                yield return null;
                own.Icicle.Tick(Time.deltaTime);
            }

            yield return Connect();
            yield return Until(() => copy.Icicle.State == IcicleState.Forming);

            // 늦게 들어와도 같은 만큼 자란 모습이다.
            Assert.That(copy.Icicle.Elapsed, Is.EqualTo(own.Icicle.Elapsed).Within(0.6f));

            // 클라가 쏜 고드름의 번호로 서버가 같은 고드름을 찾는다.
            Assert.That(Find<MapSync>(clientScene).Single().TryGetId(copy, out var id), Is.True);
            Assert.That(server.TryGet(id, out var target), Is.True);
            Assert.That(target, Is.SameAs(own));

            own.Icicle.Tick(6f);
            yield return Until(() => copy.Icicle.State == IcicleState.Ready);
            Assert.That(copy.GetComponent<Collider>().enabled, Is.True);

            own.Icicle.TakeDamage(Damage(30));
            yield return Until(() => copy.Icicle.CurrentHealth == 70);

            var landed = 0;
            copy.Icicle.Landed += _ => landed++;
            own.Icicle.TakeDamage(Damage(1000));
            yield return Until(() => copy.Icicle.State == IcicleState.Falling);
            Assert.That(copy.GetComponent<Collider>().enabled, Is.False);

            // 클라는 시간이 지나도 스스로 떨어뜨리지 않는다. 서버가 떨어뜨려야 바뀐다.
            yield return new WaitForSeconds(1f);
            Assert.That(copy.Icicle.State, Is.EqualTo(IcicleState.Falling));
            own.Icicle.Tick(1f);
            yield return Until(() => copy.Icicle.State == IcicleState.Regrowing);
            Assert.That(copy.Icicle.Elapsed, Is.LessThan(0.5f));
            Assert.That(landed, Is.Zero);
        }

        private static IEnumerator Until(Func<bool> done)
        {
            var end = Time.realtimeSinceStartup + 5f;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "5초 안에 클라에 오지 않았다.");
                yield return null;
            }
        }

        private Gate ServerGate => Find<GateLink>(serverScene).Single().Gate;

        private static DamageInfo Damage(int amount)
        {
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        // MatchRunner가 판을 시작할 때 하는 일.
        private void StartMatch()
        {
            Find<GateLink>(serverScene).Single().Bind(new Gate(Team.Player, 1000));
            foreach (var crate in Find<DestructibleLink>(serverScene))
            {
                crate.ResetNew();
            }
        }

        private IEnumerator Connect()
        {
            NetworkClient.OnConnectedEvent = () =>
            {
                NetworkClient.connection.isAuthenticated = true;
                NetworkClient.Ready();
            };
            NetworkClient.Connect("127.0.0.1");
            yield return WaitFor(() => Find<MapSync>(clientScene).Any(sync => sync.netId != 0));
            Assert.That(Find<MapSync>(clientScene).Single().netId, Is.EqualTo(server.netId));
        }

        private IEnumerator WaitForSame()
        {
            // 보낸 것이 모두 도착하고, 같아진 뒤에 더 오는 것이 없는지까지 본다.
            yield return WaitFor(() => State(clientScene) == State(serverScene));
            yield return new WaitForSecondsRealtime(0.1f);
            Assert.That(State(clientScene), Is.EqualTo(State(serverScene)));
        }

        private static string State(Scene scene)
        {
            return Find<GateLink>(scene).Single().Gate?.CurrentDurability + " " +
                   string.Join(" ", Find<DestructibleLink>(scene).Select(crate => crate.Destructible?.CurrentHealth));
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

        private static DestructibleLink Crate(Scene scene, int index)
        {
            return Find<DestructibleLink>(scene)[index];
        }

        private static T[] Find<T>(Scene scene)
        {
            return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).ToArray();
        }

        private static GameObject LoadPrefab()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
#else
            Assert.Ignore("PlayMode 테스트는 에디터에서만 돈다.");
            return null;
#endif
        }

        private static GameObject CreatePlayer(Scene scene)
        {
            var player = new GameObject("Player", typeof(NetworkIdentity));
            SceneManager.MoveGameObjectToScene(player, scene);
            return player;
        }

        private static void CreateMap(Scene scene, Vector3 position)
        {
            var map = new GameObject("Map");
            SceneManager.MoveGameObjectToScene(map, scene);
            map.transform.position = position;
            Part("Gate", 0f).AddComponent<GateLink>();
            Part("A", 3f).AddComponent<DestructibleLink>();
            Part("B", 6f).AddComponent<DestructibleLink>();

            // 켜질 때 수치를 읽으므로 값을 넣은 뒤에 켠다.
            var icicle = Part("Icicle", 9f);
            icicle.SetActive(false);
            var link = icicle.AddComponent<IcicleLink>();
            Put("settings", ScriptableObject.CreateInstance<IcicleSettingsAsset>());
            Put("hitCollider", icicle.GetComponent<Collider>());
            Put("ground", icicle.transform);
            icicle.SetActive(true);

            void Put(string field, Object value)
            {
                typeof(IcicleLink).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(link, value);
            }

            GameObject Part(string name, float x)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name;
                part.transform.SetParent(map.transform);
                part.transform.localPosition = new Vector3(x, 0f, 0f);
                return part;
            }
        }
    }
}
