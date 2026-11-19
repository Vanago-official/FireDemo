using FireDemo.Net;
using NUnit.Framework;

namespace FireDemo.Tests.Net
{
    public class ConnectionAddressTests
    {
        [Test]
        public void PlainIp_UsesDefaultPort()
        {
            Assert.IsTrue(ConnectionAddress.TryParse("192.168.1.10", 7777, out var a));
            Assert.AreEqual("192.168.1.10", a.Ip);
            Assert.AreEqual(7777, a.Port);
        }

        [Test]
        public void IpWithPort_ParsesPort()
        {
            Assert.IsTrue(ConnectionAddress.TryParse(" 127.0.0.1:9000 ", 7777, out var a));
            Assert.AreEqual("127.0.0.1", a.Ip);
            Assert.AreEqual(9000, a.Port);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("abc")]
        [TestCase("1")]
        [TestCase("1.2.3")]
        [TestCase("300.1.1.1")]
        [TestCase("127.0.0.1:")]
        [TestCase("127.0.0.1:0")]
        [TestCase("127.0.0.1:70000")]
        [TestCase("127.0.0.1:12:34")]
        [TestCase("::1")]
        public void Garbage_IsRejected(string input)
        {
            Assert.IsFalse(ConnectionAddress.TryParse(input, 7777, out _));
        }
    }
}
