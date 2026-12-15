using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace BookingManagement.Service.WebSockets;

public sealed record BookingNotificationMessage(
    string TransactionId,
    string ResourceId,
    string EventType,
    int RemainingCapacity);

public sealed class BookingNotificationHub
{
    private sealed record Subscriber(WebSocket Socket, HashSet<string> Resources);

    private readonly ConcurrentDictionary<string, Subscriber> _subscribers = new();

    public string Register(WebSocket socket)
    {
        var id = Guid.NewGuid().ToString("N");
        _subscribers[id] = new Subscriber(socket, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        return id;
    }

    public void Unregister(string clientId) => _subscribers.TryRemove(clientId, out _);

    public async Task HandleMessageAsync(string clientId, string rawJson, CancellationToken ct)
    {
        if (!_subscribers.TryGetValue(clientId, out var sub)) return;

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var action = root.TryGetProperty("action", out var a) ? a.GetString() : null;
            var resourceId = root.TryGetProperty("resourceId", out var r) ? r.GetString() : null;

            if (!string.Equals(action, "subscribe", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(resourceId))
            {
                await SendJsonAsync(sub.Socket, new { status = "error", message = "Expected JSON {\"action\":\"subscribe\",\"resourceId\":\"<id>\"}." }, ct);
                return;
            }

            lock (sub.Resources) { sub.Resources.Add(resourceId); }
            await SendJsonAsync(sub.Socket, new { status = "subscribed", resourceId }, ct);
        }
        catch (JsonException)
        {
            await SendJsonAsync(sub.Socket, new { status = "error", message = "Invalid JSON payload." }, ct);
        }
    }

    public async Task BroadcastAsync(BookingNotificationMessage msg, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(msg);
        var bytes = Encoding.UTF8.GetBytes(payload);
        var seg = new ArraySegment<byte>(bytes);

        foreach (var kvp in _subscribers)
        {
            var sub = kvp.Value;
            bool subscribed;
            lock (sub.Resources) { subscribed = sub.Resources.Contains(msg.ResourceId); }
            if (!subscribed || sub.Socket.State != WebSocketState.Open) continue;

            await sub.Socket.SendAsync(seg, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
    }

    private static Task SendJsonAsync(WebSocket socket, object obj, CancellationToken ct)
    {
        if (socket.State != WebSocketState.Open) return Task.CompletedTask;
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj));
        return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, endOfMessage: true, ct);
    }
}
