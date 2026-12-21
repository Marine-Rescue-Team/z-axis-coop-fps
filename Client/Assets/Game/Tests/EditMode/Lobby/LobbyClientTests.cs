using Game.Shared;
using Game.Shared.Matchmaking;
using Game.Shared.Rooms;
using NUnit.Framework;
using UnityEngine;

namespace Game.Lobby.Tests
{
    public sealed class LobbyClientTests
    {
        [TestCase("http://127.0.0.1:5270", "http://127.0.0.1:5270")]
        [TestCase("http://127.0.0.1:5270/", "http://127.0.0.1:5270")]
        [TestCase(" https://lobby.example.com ", "https://lobby.example.com")]
        public void TryNormalize_AcceptsHttpAddresses(string value, string expected)
        {
            Assert.That(LobbyServerAddress.TryNormalize(value, out var url), Is.True);
            Assert.That(url, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("127.0.0.1:5270")]
        [TestCase("ftp://127.0.0.1")]
        public void TryNormalize_RejectsOthers(string value)
        {
            Assert.That(LobbyServerAddress.TryNormalize(value, out _), Is.False);
        }

        [Test]
        public void Resolve_UsesLobbyUrlArgument()
        {
            var args = new[] { "Game.exe", "-lobbyUrl", "http://10.0.0.5:5270/" };

            Assert.That(LobbyServerAddress.Resolve(args), Is.EqualTo("http://10.0.0.5:5270"));
        }

        [Test]
        public void Resolve_FallsBackWhenMissingOrInvalid()
        {
            Assert.That(LobbyServerAddress.Resolve(new[] { "Game.exe" }), Is.EqualTo(LobbyServerAddress.Default));
            Assert.That(LobbyServerAddress.Resolve(new[] { "Game.exe", "-lobbyUrl" }), Is.EqualTo(LobbyServerAddress.Default));
            Assert.That(LobbyServerAddress.Resolve(new[] { "-lobbyUrl", "nope" }, "http://x:1"), Is.EqualTo("http://x:1"));
        }

        [Test]
        public void FindRoomPath_HasCodeAndProtocolVersion()
        {
            Assert.That(LobbyClient.FindRoomPath("AB2CD"),
                Is.EqualTo("/rooms/AB2CD?protocolVersion=" + ProtocolVersion.Current));
        }

        [Test]
        public void RequestBodies_UseServerFieldNames()
        {
            Assert.That(JsonUtility.ToJson(new CreateRoomRequest { ProtocolVersion = 1 }),
                Is.EqualTo("{\"ProtocolVersion\":1}"));
            Assert.That(JsonUtility.ToJson(new QuickMatchRequest { ProtocolVersion = 1 }),
                Is.EqualTo("{\"ProtocolVersion\":1}"));
        }

        [Test]
        public void Constructor_NormalizesBaseUrl()
        {
            Assert.That(new LobbyClient("http://127.0.0.1:5270/").BaseUrl, Is.EqualTo("http://127.0.0.1:5270"));
        }

        [TestCase(LobbyErrors.RoomFull)]
        [TestCase(LobbyErrors.VersionMismatch)]
        [TestCase(LobbyClientErrors.NetworkError)]
        [TestCase(LobbyClientErrors.InvalidResponse)]
        [TestCase(LobbyClientErrors.InvalidAddress)]
        [TestCase(LobbyClientErrors.Unexpected)]
        public void ErrorText_HasMessageForKnownCodes(string error)
        {
            Assert.That(LobbyErrorText.Describe(error), Is.Not.Empty.And.Not.StartWith("알 수 없는"));
        }
    }
}
