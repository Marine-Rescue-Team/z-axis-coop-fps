using NUnit.Framework;

namespace Game.Net.Tests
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
        public void TryParse_PartialArguments_Fails()
        {
            Assert.That(RoomServerArgs.TryParse(new[] { "-port", "7781" }, out _, out var error), Is.False);
            Assert.That(error, Is.Not.Null);
        }

        [Test]
        public void ToString_HidesKey()
        {
            RoomServerArgs.TryParse(Valid, out var args, out _);

            Assert.That(args.ToString(), Does.Not.Contain("secret"));
        }
    }
}
