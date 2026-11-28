using System.Net;
using System.Net.Sockets;
using SetNet.Config;
using SetNet.Core.Transport;
using SetNet.InMemory;
using SetNet.WebSockets;

await RoundTripAsync("InMemory", new Configuration { Host = "package-smoke", Port = 1 }.UseInMemory(), verifyPeerEof: true);
Console.WriteLine("InMemory: package round trip and shutdown passed.");
await RoundTripAsync("WebSockets", new Configuration { Host = "127.0.0.1", Port = FindLoopbackPort() }.UseWebSockets());
Console.WriteLine("WebSockets: package round trip and shutdown passed.");

static async Task RoundTripAsync(string name, Configuration config, bool verifyPeerEof = false)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var ct = timeout.Token;
    var transport = config.CustomTransport!;
    using var listener = transport.CreateListener(config);
    listener.Start();
    var accepting = listener.AcceptAsync(ct);
    using var client = await transport.CreateConnector(config).ConnectAsync(config, ct).WaitAsync(ct);
    using var server = (await accepting.WaitAsync(ct)
        ?? throw new InvalidOperationException($"{name}: no accepted connection.")).Connection;
    byte[] payload = [1, 2, 3, 4];

    await client.SendAsync(42, payload, DeliveryMethod.Reliable, ct: ct).WaitAsync(ct);
    AssertMessage(await server.ReceiveAsync(ct).AsTask().WaitAsync(ct), 42, payload);
    await server.SendAsync(43, payload, DeliveryMethod.Reliable, ct: ct).WaitAsync(ct);
    AssertMessage(await client.ReceiveAsync(ct).AsTask().WaitAsync(ct), 43, payload);
    if (verifyPeerEof)
    {
        var next = server.ReceiveAsync(ct).AsTask();
        client.Dispose();
        if (await next.WaitAsync(ct) is not null)
            throw new InvalidOperationException("InMemory: peer shutdown should produce EOF.");
    }
}

static void AssertMessage(TransportMessage? message, ushort type, byte[] payload)
{
    if (message is not { } frame || frame.Type != type || !frame.Payload.AsSpan().SequenceEqual(payload))
        throw new InvalidOperationException($"Did not receive the expected frame {type}.");
}

static int FindLoopbackPort()
{
    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    return ((IPEndPoint)socket.LocalEndPoint!).Port;
}
