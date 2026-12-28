using NUnit.Framework;

namespace Game.Server.Tests
{
    public sealed class RoomServerArgsTests
    {
        private static readonly string[] Valid =
        {
            "RoomServer.exe", "-port", "7781", "-room", "ab2cd", "-lobbyUrl", "http://127.0.0.1:5270/", "-lobbyKey", "secret",
        };

        [Test]
        public void TryParse_ReadsAllArguments()
        {
            Assert.That(RoomServerArgs.TryParse(Valid, out var args, out var error), Is.True);
            Assert.That(error, Is.Null);
            Assert.That(args.Port, Is.EqualTo(7781));
            Assert.That(args.RoomCode, Is.EqualTo("AB2CD"));
            Assert.That(args.LobbyUrl, Is.EqualTo("http://127.0.0.1:5270"));
            Assert.That(args.LobbyKey, Is.EqualTo("secret"));
        }

        [Test]
        public void TryParse_NoServerArguments_IsNormalClient()
        {
            Assert.That(RoomServerArgs.TryParse(new[] { "Game.exe", "-screen-width", "800" }, out var args, out var error),
                Is.False);
            Assert.That(args, Is.Null);
            Assert.That(error, Is.Null);
        }

        [TestCase("-port", "0")]
        [TestCase("-port", "70000")]
        [TestCase("-room", "AB1CD")]
        [TestCase("-lobbyUrl", "127.0.0.1:5270")]
        [TestCase("-lobbyKey", "")]
        public void TryParse_BadValue_FailsWithReason(string name, string value)
        {
            var args = (string[])Valid.Clone();
            args[System.Array.IndexOf(args, name) + 1] = value;

            Assert.That(RoomServerArgs.TryParse(args, out _, out var error), Is.False);
            Assert.That(error, Does.Contain(name));
        }

        [Test]
        public void TryParse_ReadsAllArguments_IsNotStandalone()
        {
            RoomServerArgs.TryParse(Valid, out var args, out _);

            Assert.That(args.IsStandalone, Is.False);
        }

        [Test]
        public void TryParse_PortOnly_IsStandalone()
        {
            Assert.That(RoomServerArgs.TryParse(new[] { "RoomServer.exe", "-port", "7777" }, out var args, out var error),
                Is.True);
            Assert.That(error, Is.Null);
            Assert.That(args.IsStandalone, Is.True);
            Assert.That(args.Port, Is.EqualTo(7777));
            Assert.That(args.RoomCode, Is.Null);
            Assert.That(args.LobbyUrl, Is.Null);
            Assert.That(args.LobbyKey, Is.Null);
            Assert.That(args.ToString(), Does.Contain("7777"));
        }

        [TestCase("0")]
        [TestCase("abc")]
        public void TryParse_PortOnlyBadValue_Fails(string value)
        {
            Assert.That(RoomServerArgs.TryParse(new[] { "-port", value }, out _, out var error), Is.False);
            Assert.That(error, Does.Contain("-port"));
        }

        [TestCase("-room", "AB2CD")]
        [TestCase("-lobbyUrl", "http://127.0.0.1:5270")]
        [TestCase("-lobbyKey", "secret")]
        public void TryParse_PartialLobbyArguments_Fails(string name, string value)
        {
            Assert.That(RoomServerArgs.TryParse(new[] { "-port", "7781", name, value }, out _, out var error), Is.False);
            Assert.That(error, Is.Not.Null);
        }

        [Test]
        public void TryParse_LobbyArgumentsWithoutPort_Fails()
        {
            var args = new[] { "-room", "AB2CD", "-lobbyUrl", "http://127.0.0.1:5270", "-lobbyKey", "secret" };

            Assert.That(RoomServerArgs.TryParse(args, out _, out var error), Is.False);
            Assert.That(error, Does.Contain("-port"));
        }

        [Test]
        public void Usage_NamesEveryArgument()
        {
            foreach (var name in new[] { "-port", "-room", "-lobbyUrl", "-lobbyKey" })
            {
                Assert.That(RoomServerArgs.Usage, Does.Contain(name));
            }
        }

        [Test]
        public void ToString_HidesKey()
        {
            RoomServerArgs.TryParse(Valid, out var args, out _);

            Assert.That(args.ToString(), Does.Not.Contain("secret"));
        }
    }
}
