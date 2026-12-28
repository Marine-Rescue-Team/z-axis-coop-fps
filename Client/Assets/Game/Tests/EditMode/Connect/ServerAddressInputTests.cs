using NUnit.Framework;

namespace Game.Connect.Tests
{
    public class ServerAddressInputTests
    {
        [TestCase("127.0.0.1", "7777", "127.0.0.1", 7777)]
        [TestCase("  192.168.0.5 ", " 7000 ", "192.168.0.5", 7000)]
        [TestCase("game.example.com", "1", "game.example.com", 1)]
        [TestCase("localhost", "65535", "localhost", 65535)]
        [TestCase("10.0.0.2:7100", "7777", "10.0.0.2", 7100, Description = "붙여 넣은 포트가 포트 칸보다 앞선다")]
        [TestCase("::1", "7777", "::1", 7777, Description = "콜론이 여럿이면 IPv6 주소")]
        [TestCase("[::1]:7100", "7777", "::1", 7100)]
        [TestCase("[::1]", "7777", "::1", 7777)]
        [TestCase("127.0.0.1 : 7100", "7777", "127.0.0.1", 7100)]
        public void Reads(string host, string port, string expectedHost, int expectedPort)
        {
            Assert.That(ServerAddressInput.TryParse(host, port, out var parsedHost, out var parsedPort, out var error), Is.True);
            Assert.That(parsedHost, Is.EqualTo(expectedHost));
            Assert.That(parsedPort, Is.EqualTo(expectedPort));
            Assert.That(error, Is.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("a b")]
        [TestCase("http://127.0.0.1")]
        [TestCase(":7777")]
        [TestCase("[]")]
        [TestCase("0.0.0.0")]
        [TestCase("[::]:7777")]
        [TestCase("]:7777")]
        public void RejectsHost(string host)
        {
            Assert.That(ServerAddressInput.TryParse(host, "7777", out _, out _, out var error), Is.False);
            Assert.That(error, Is.EqualTo(ServerAddressInput.HostError));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("65536")]
        [TestCase("7,777")]
        [TestCase("abc")]
        public void RejectsPort(string port)
        {
            Assert.That(ServerAddressInput.TryParse("127.0.0.1", port, out _, out _, out var error), Is.False);
            Assert.That(error, Is.EqualTo(ServerAddressInput.PortError));
        }

        [Test]
        public void Defaults_AreValid()
        {
            Assert.That(ServerAddressInput.TryParse(ServerAddressInput.DefaultHost, ServerAddressInput.DefaultPort,
                out _, out _, out _), Is.True);
        }
    }
}
