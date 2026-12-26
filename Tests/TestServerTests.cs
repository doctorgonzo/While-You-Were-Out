using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

public class TestServerTests
{
    [Test]
    public void ItNeverTakesAnotherServerForItsOwn()
    {
        using var server = new TestServer();
        server.Stop();
        using var other = new TcpListener(IPAddress.Loopback, new Uri(server.Address).Port);
        other.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var caller = await other.AcceptTcpClientAsync();
                var line = caller.GetStream();
                await line.ReadAsync(new byte[4096]);
                await line.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"));
            }
        });
        Assert.That(server.TryStart(), Is.False, "that was somebody else answering");
        Assert.That(server.Said, Does.Contain("address already in use"));
    }
}
