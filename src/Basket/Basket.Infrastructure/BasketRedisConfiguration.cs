using StackExchange.Redis;

namespace Basket.Infrastructure;

// NFR-REL-03: Redis is only a cache (ADR-0006), so the client is tuned to
// give up fast and let CachedBasketRepository fall through to Postgres,
// rather than make every basket request wait out a Redis outage. These
// settings override whatever the connection string says: they are the
// service's policy for the cache, not per-environment tuning.
public static class BasketRedisConfiguration
{
    // A healthy local/in-cluster Redis answers in well under a millisecond;
    // 1 s only bounds how long a hung (connected but silent) Redis can hold
    // a request. The client's default is 5 s for each of these.
    private const int TimeoutMilliseconds = 1000;

    public static ConfigurationOptions Create(string connectionString)
    {
        var options = ConfigurationOptions.Parse(connectionString);

        // Don't throw when Redis is down at the first connect - create the
        // multiplexer anyway and keep reconnecting in the background, so
        // the cache comes back on its own once Redis does.
        options.AbortOnConnectFail = false;

        // While disconnected, fail commands immediately instead of queueing
        // them in the backlog until AsyncTimeout (the 5 s wait the outage
        // test exposed).
        options.BacklogPolicy = BacklogPolicy.FailFast;

        options.ConnectTimeout = TimeoutMilliseconds;
        options.SyncTimeout = TimeoutMilliseconds;
        options.AsyncTimeout = TimeoutMilliseconds;
        return options;
    }
}
