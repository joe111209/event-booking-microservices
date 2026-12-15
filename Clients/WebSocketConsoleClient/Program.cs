using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

var wsUrl = args.Length > 0 ? args[0] : (Environment.GetEnvironmentVariable("WS_BOOKINGS_URL") ?? "ws://localhost:8080/ws/bookings");
var resourceId = args.Length > 1 ? args[1] : (Environment.GetEnvironmentVariable("RESOURCE_ID") ?? "4282-R1");
var token = args.Length > 2 ? args[2] : (Environment.GetEnvironmentVariable("JWT_TOKEN") ?? "");

using var socket = new ClientWebSocket();
if (!string.IsNullOrWhiteSpace(token))
{
    socket.Options.SetRequestHeader("Authorization", $"Bearer {token}");
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

Console.WriteLine($"Connecting to {wsUrl} ...");
await socket.ConnectAsync(new Uri(wsUrl), cts.Token);
Console.WriteLine("Connected. Sending invalid subscription test first...");

await SendJsonAsync(socket, new { action = "invalid" }, cts.Token);
await ReceiveOnceAsync(socket, cts.Token);

Console.WriteLine($"Subscribing to resource '{resourceId}'...");
await SendJsonAsync(socket, new { action = "subscribe", resourceId }, cts.Token);
await ReceiveOnceAsync(socket, cts.Token);

Console.WriteLine("Listening for booking notifications (Ctrl+C to exit)...");
var buffer = new byte[4096];
while (socket.State == WebSocketState.Open && !cts.Token.IsCancellationRequested)
{
    var res = await socket.ReceiveAsync(buffer, cts.Token);
    if (res.MessageType == WebSocketMessageType.Close)
    {
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
        break;
    }

    if (res.MessageType == WebSocketMessageType.Text)
    {
        var msg = Encoding.UTF8.GetString(buffer, 0, res.Count);
        Console.WriteLine($"[{DateTime.UtcNow:O}] NOTIFICATION: {msg}");
    }
}

static Task SendJsonAsync(ClientWebSocket ws, object payload, CancellationToken ct)
{
    var json = JsonSerializer.Serialize(payload);
    return ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, endOfMessage: true, ct);
}

static async Task ReceiveOnceAsync(ClientWebSocket ws, CancellationToken ct)
{
    var buffer = new byte[4096];
    var res = await ws.ReceiveAsync(buffer, ct);
    var text = Encoding.UTF8.GetString(buffer, 0, res.Count);
    Console.WriteLine($"SERVER REPLY: {text}");
}
