using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using StackExchange.Redis;
using StackExchange.Redis.Configuration;

namespace Soenneker.Redis.Client;

/// <summary>Connects each physical Redis connection to an authenticated Garnet WebSocket endpoint.</summary>
public sealed class GarnetWebSocketTunnel : Tunnel
{
    private readonly Uri _endpoint;
    private readonly string _authorization;
    private readonly TimeSpan _connectTimeout;

    public GarnetWebSocketTunnel(Uri endpoint, string token, TimeSpan? connectTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != "wss")
            throw new ArgumentException("The Garnet endpoint must use wss://.", nameof(endpoint));

        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(30);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_connectTimeout, TimeSpan.Zero, nameof(connectTimeout));
        _endpoint = endpoint;
        _authorization = $"Bearer {token}";
    }

    public override ValueTask<EndPoint?> GetSocketConnectEndpointAsync(EndPoint endpoint, CancellationToken cancellationToken) => default;

    public override async ValueTask<Stream?> BeforeAuthenticateAsync(EndPoint endpoint, ConnectionType connectionType,
        Socket? socket, CancellationToken cancellationToken)
    {
        var webSocket = new ClientWebSocket();
        try
        {
            webSocket.Options.SetRequestHeader("Authorization", _authorization);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_connectTimeout);
            await webSocket.ConnectAsync(_endpoint, timeout.Token).ConfigureAwait(false);
            return WebSocketStream.Create(webSocket, WebSocketMessageType.Binary, ownsWebSocket: true);
        }
        catch
        {
            webSocket.Dispose();
            throw;
        }
    }
}
