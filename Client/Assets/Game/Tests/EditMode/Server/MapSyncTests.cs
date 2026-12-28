using System.Text.RegularExpressions;
using Game.Core;
using Game.Net;
using Game.Runtime;
using Mirror;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Server.Tests
{
    /// <summary>접속할 때 보내는 거점과 상자의 상태(#200). 서버와 클라의 맵을 씬 두 개로 만든다.</summary>
    public sealed class MapSyncTests
    {
        private Scene serverScene;
        private Scene clientScene;

        [SetUp]
        public void SetUp()
        {
            serverScene = EditorSceneManager.NewPreviewScene();
            clientScene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            MatchViews.Clear();
            EditorSceneManager.ClosePreviewScene(serverScene);
            EditorSceneManager.ClosePreviewScene(clientScene);
        }

        [Test]
        public void Join_ReceivesTheCurrentState()
        {
            var server = Map(serverScene, "A", "B", "C");
            var client = Map(clientScene, "A", "B", "C");
            Gate(server).Bind(new Gate(Team.Player, 2500));
            Gate(server).Gate.TakeDamage(new DamageInfo(700, DamageKind.NormalAttack));
            foreach (var crate in Crates(server))
            {
                crate.ResetNew();
            }

            Crates(server)[1].Destructible.TakeDamage(new DamageInfo(20, DamageKind.NormalAttack));
            Crates(server)[2].Destructible.Break();

            Join(server, client);

            Assert.That(Gate(client).Gate.CurrentDurability, Is.EqualTo(1800));
            Assert.That(Gate(client).Gate.MaxDurability, Is.EqualTo(2500));
            Assert.That(MatchViews.Base, Is.SameAs(Gate(client).View));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(Crates(client)[i].Destructible.CurrentHealth, Is.EqualTo(Crates(server)[i].Destructible.CurrentHealth));
                Assert.That(Crates(client)[i].GetComponent<Collider>().enabled, Is.EqualTo(i != 2));
                Assert.That(server.TryGetId(Crates(server)[i], out var id), Is.True);
                Assert.That(client.TryGet(id, out var found), Is.True);
                Assert.That(found, Is.SameAs(Crates(client)[i]));
            }

            Assert.That(server.TryGetId(server, out _), Is.False);
            Assert.That(client.TryGet(0, out _), Is.False);
            Assert.That(client.TryGet(99, out _), Is.False);
        }

        [Test]
        public void Join_BeforeTheMatchStarts_LeavesThemUnbound()
        {
            var server = Map(serverScene, "A");
            var client = Map(clientScene, "A");

            Join(server, client);

            Assert.That(Gate(client).Gate, Is.Null);
            Assert.That(Crates(client)[0].Destructible, Is.Null);
            Assert.That(MatchViews.Base, Is.Null);
        }

        [TestCase("A")]
        [TestCase("B", "A")]
        public void DifferentMap_LogsAnError_AndChangesNothing(params string[] clientCrates)
        {
            var server = Map(serverScene, "A", "B");
            var client = Map(clientScene, clientCrates);
            Crates(server)[0].ResetNew();
            LogAssert.Expect(LogType.Error, new Regex("맵이 서버와 달라"));

            Join(server, client);

            Assert.That(Crates(client)[0].Destructible, Is.Null);
            Assert.That(client.TryGetId(Crates(client)[0], out _), Is.False);
        }

        private static MapSync Map(Scene scene, params string[] crates)
        {
            var map = new GameObject("Map");
            SceneManager.MoveGameObjectToScene(map, scene);
            var gate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.transform.SetParent(map.transform);
            gate.AddComponent<GateLink>();
            foreach (var name in crates)
            {
                var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crate.name = name;
                crate.transform.SetParent(map.transform);
                crate.AddComponent<DestructibleLink>();
            }

            var sync = new GameObject("Sync");
            SceneManager.MoveGameObjectToScene(sync, scene);
            sync.AddComponent<NetworkIdentity>();
            return sync.AddComponent<MapSync>();
        }

        private static void Join(MapSync server, MapSync client)
        {
            server.OnStartServer();
            using var writer = NetworkWriterPool.Get();
            server.OnSerialize(writer, true);
            using var reader = NetworkReaderPool.Get(writer.ToArraySegment());
            client.OnDeserialize(reader, true);
            Assert.That(reader.Remaining, Is.Zero);
            server.OnStopServer();
        }

        private static GateLink Gate(MapSync sync)
        {
            return Root(sync).GetComponentInChildren<GateLink>();
        }

        private static DestructibleLink[] Crates(MapSync sync)
        {
            return Root(sync).GetComponentsInChildren<DestructibleLink>();
        }

        private static GameObject Root(MapSync sync)
        {
            return System.Array.Find(sync.gameObject.scene.GetRootGameObjects(), root => root.name == "Map");
        }
    }
}
