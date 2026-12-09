using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Security;

/// <summary>
/// Counts requests per key over a sliding window, in memory (per replica, lost on restart: it is a brake against
/// floods, not a record). Keys are stored hashed, so an IP address or an email is never kept in the clear, and nothing
/// goes to the database.
/// </summary>
public sealed class SlidingWindowLimiter(TimeProvider clock)
{
    private const int PruneAbove = 5000;
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _hits = new();

    /// <summary>Counts one hit for <paramref name="key"/> and says whether it is within <paramref name="limit"/> per <paramref name="window"/>.</summary>
    public bool TryAcquire(string scope, string key, int limit, TimeSpan window)
    {
        if (limit <= 0) return false;
        var now = clock.GetUtcNow();
        if (_hits.Count > PruneAbove) Prune(now - window);

        var queue = _hits.GetOrAdd(scope + ":" + Hash(key), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= window) queue.Dequeue();
            if (queue.Count >= limit) return false;
            queue.Enqueue(now);
            return true;
        }
    }

    private void Prune(DateTimeOffset before)
    {
        foreach (var (k, q) in _hits)
        {
            bool idle;
            lock (q) idle = q.Count == 0 || q.Peek() < before && q.Last() < before;
            if (idle) _hits.TryRemove(k, out _);
        }
    }

    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
}
