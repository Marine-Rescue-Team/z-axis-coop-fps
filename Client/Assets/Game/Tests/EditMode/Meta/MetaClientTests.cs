using Game.Shared;
using Game.Shared.Matchmaking;
using Game.Shared.Rooms;
using NUnit.Framework;
using UnityEngine;

namespace Game.Meta.Tests
{
    public sealed class MetaClientTests
    {
        [TestCase("http://127.0.0.1:5270", "http://127.0.0.1:5270")]
        [TestCase("http://127.0.0.1:5270/", "http://127.0.0.1:5270")]
        [TestCase(" https://meta.example.com ", "https://meta.example.com")]
        public void TryNormalize_AcceptsHttpAddresses(string value, string expected)
        {
            Assert.That(MetaServerAddress.TryNormalize(value, out var url), Is.True);
            Assert.That(url, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("127.0.0.1:5270")]
        [TestCase("ftp://127.0.0.1")]
        public void TryNormalize_RejectsOthers(string value)
        {
            Assert.That(MetaServerAddress.TryNormalize(value, out _), Is.False);
        }

        [Test]
        public void Resolve_UsesMetaUrlArgument()
        {
            var args = new[] { "Game.exe", "-metaUrl", "http://10.0.0.5:5270/" };

            Assert.That(MetaServerAddress.Resolve(args), Is.EqualTo("http://10.0.0.5:5270"));
        }

        [Test]
        public void Resolve_FallsBackWhenMissingOrInvalid()
        {
            Assert.That(MetaServerAddress.Resolve(new[] { "Game.exe" }), Is.EqualTo(MetaServerAddress.Default));
            Assert.That(MetaServerAddress.Resolve(new[] { "Game.exe", "-metaUrl" }), Is.EqualTo(MetaServerAddress.Default));
            Assert.That(MetaServerAddress.Resolve(new[] { "-metaUrl", "nope" }, "http://x:1"), Is.EqualTo("http://x:1"));
        }

        [Test]
        public void FindRoomPath_HasCodeAndProtocolVersion()
        {
            Assert.That(MetaClient.FindRoomPath("AB2CD"),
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
            Assert.That(new MetaClient("http://127.0.0.1:5270/").BaseUrl, Is.EqualTo("http://127.0.0.1:5270"));
        }

        [TestCase(MetaErrors.RoomFull)]
        [TestCase(MetaErrors.VersionMismatch)]
        [TestCase(MetaClientErrors.NetworkError)]
        public void ErrorText_HasMessageForKnownCodes(string error)
        {
            Assert.That(MetaErrorText.Describe(error), Is.Not.Empty.And.Not.StartWith("알 수 없는"));
        }
    }
}
