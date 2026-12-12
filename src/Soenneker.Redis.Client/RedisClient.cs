using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Soenneker.Dictionaries.Singletons;
using Soenneker.Extensions.Task;
using Soenneker.Redis.Client.Abstract;
using StackExchange.Redis;

namespace Soenneker.Redis.Client;

public sealed class RedisClient : IRedisClient
{
    private readonly ILogger<RedisClient> _logger;
    private readonly string? _connectionString;

    private readonly string? _webSocketUrl;
    private readonly string? _webSocketToken;

    private readonly SingletonDictionary<ConnectionMultiplexer, string> _clients;

    public RedisClient(IConfiguration config, ILogger<RedisClient> logger)
    {
        _logger = logger;
        _connectionString = config["Azure:Redis:ConnectionString"];
        _webSocketUrl = config["Azure:Redis:WebSocket:Url"];
        _webSocketToken = config["Azure:Redis:WebSocket:Token"];

        _clients = new SingletonDictionary<ConnectionMultiplexer, string>(Connect);
    }

    private async ValueTask<ConnectionMultiplexer> Connect(string _, string connectionString, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ConfigurationOptions options = ConfigurationOptions.Parse(connectionString);
        if (connectionString == _connectionString && !string.IsNullOrWhiteSpace(_webSocketUrl))
        {
            if (!Uri.TryCreate(_webSocketUrl, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != "wss")
                throw new InvalidOperationException("Azure:Redis:WebSocket:Url must be an absolute wss:// URL.");
            if (string.IsNullOrWhiteSpace(_webSocketToken))
                throw new InvalidOperationException("Configure Azure:Redis:WebSocket:Token for the WebSocket endpoint.");
            if (!options.Ssl)
                throw new InvalidOperationException("Set ssl=true in the Redis connection string for the Garnet TLS listener.");

            options.Tunnel = new GarnetWebSocketTunnel(endpoint, _webSocketToken, TimeSpan.FromMilliseconds(options.ConnectTimeout));
        }

        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(">> REDIS: Connecting to {endpoint} ...", options.ToString(false));

        options.AllowAdmin = true;

        return await ConnectionMultiplexer.ConnectAsync(options)
                                          .NoSync();
    }

    public ValueTask<ConnectionMultiplexer> Get(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            throw new System.InvalidOperationException("Configure Azure:Redis:ConnectionString or use Get(connectionString).");

        return _clients.Get(_connectionString, _connectionString, cancellationToken);
    }

    public ValueTask<ConnectionMultiplexer> Get(string connectionString, CancellationToken cancellationToken = default) =>
        _clients.Get(connectionString, connectionString, cancellationToken);

    /// <summary>
    /// Asynchronously releases resources used by the current instance.
    /// </summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public ValueTask DisposeAsync()
    {
        _logger.LogDebug(">> REDIS: Disposing...");
        return _clients.DisposeAsync();
    }

    /// <summary>
    /// Releases resources used by the current instance.
    /// </summary>
    public void Dispose()
    {
        _logger.LogDebug(">> REDIS: Disposing...");
        _clients.Dispose();
    }
}
