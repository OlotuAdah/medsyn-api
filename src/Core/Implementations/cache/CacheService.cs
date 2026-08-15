using System.Text.Json;
using Core.Common.Settings;
using Core.Interfaces.cache;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;



namespace Core.Implementations.cache;

/// <summary>
/// Initializes a new instance of the <see cref="CacheService"/> class.
/// </summary>
public class CacheService(IDistributedCache cache, IOptions<CacheSettings> cacheSettings) : ICacheService
{
    private readonly IDistributedCache _cache = cache;
    private readonly CacheSettings _cacheSettings = cacheSettings.Value;
    private TimeSpan _slidingExpirationTime;
    private TimeSpan _absoluteExpirationTime;

    /// <summary>
    /// Configures the cache expiration settings.
    /// </summary>
    private void _ConfigureCache(double slidingExpirationInSeconds, double absoluteExpirationInSeconds)
    {
        _slidingExpirationTime = TimeSpan.FromSeconds(slidingExpirationInSeconds);
        _absoluteExpirationTime = TimeSpan.FromSeconds(absoluteExpirationInSeconds);
    }

    /// <summary>
    /// Removes a cache entry by key.
    /// </summary>
    public async Task RemoveAsync(string key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        await _cache.RemoveAsync(key);
    }

    /// <summary>
    /// Refreshes a cache entry to reset its expiration time.
    /// </summary>
    public async Task RefreshAsync(string key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        await _cache.RefreshAsync(key);
    }

    /// <summary>
    /// Retrieves a cached item asynchronously.
    /// </summary>
    public async Task<T> GetAsync<T>(string key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        var data = await _cache.GetAsync(key);
        if (data == null) return default!;

        var jsonString = System.Text.Encoding.UTF8.GetString(data);
        try
        {
            return JsonSerializer.Deserialize<T>(jsonString)!;
        }
        catch
        {
            // If direct deserialization fails, try deserializing from a serialized string
            if (typeof(T) == typeof(string))
                return (T)(object)jsonString;
            return default!;
        }
    }

    /// <summary>s
    /// Retrieves a cached item synchronously.
    /// </summary>
    public T Get<T>(string key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));

        var data = _cache.Get(key);
        return data == null ? default! : JsonSerializer.Deserialize<T>(data)!;
    }

    /// <summary>
    /// Gets expiration values in seconds from minutes.
    /// </summary>
    private (int slidingExpirationInSeconds, int absoluteExpirationInSeconds) GetExpirationValues(int minutes)
    {
        if (minutes < 0) throw new ArgumentException("Minutes must be a non-negative integer.");
        var totalSeconds = minutes * 60;
        return (totalSeconds, totalSeconds);
    }

    /// <summary>
    /// Sets an item in cache with default expiration settings.
    /// </summary>
    public async Task SetItemAsync<T>(string key, T value, int lifeSpanInMinutes = 0)
    {
        (int slidingExpirationInSeconds, int absoluteExpirationInSeconds) result = GetExpirationValues(lifeSpanInMinutes);
        await SetAsync(key, value, result.absoluteExpirationInSeconds, result.slidingExpirationInSeconds);
    }

    /// <summary>
    /// Sets a cache entry asynchronously with expiration settings.
    /// </summary>
    public async Task SetAsync<T>(string key, T value, int slidingExpirationInSeconds = 0,
        int absoluteExpirationInSeconds = 0)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));

        var byteValue = JsonSerializer.SerializeToUtf8Bytes(value);

        slidingExpirationInSeconds = slidingExpirationInSeconds <= 0
            ? _cacheSettings.DefaultSlidingExpirationInSeconds
            : slidingExpirationInSeconds;
        absoluteExpirationInSeconds = absoluteExpirationInSeconds <= 0
            ? _cacheSettings.DefaultAbsoluteExpirationInSeconds
            : absoluteExpirationInSeconds;

        _ConfigureCache(slidingExpirationInSeconds, absoluteExpirationInSeconds);

        await _cache.SetAsync(key, byteValue, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(absoluteExpirationInSeconds),
            SlidingExpiration = TimeSpan.FromSeconds(slidingExpirationInSeconds)
        });
    }

    /// <summary>
    /// Sets a cache entry synchronously with expiration settings.
    /// </summary>
    public void Set<T>(string key, T value, int slidingExpirationInSeconds = 0, int absoluteExpirationInSeconds = 0)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));

        var byteValue = JsonSerializer.SerializeToUtf8Bytes(value);

        slidingExpirationInSeconds = slidingExpirationInSeconds <= 0
            ? _cacheSettings.DefaultSlidingExpirationInSeconds
            : slidingExpirationInSeconds;
        absoluteExpirationInSeconds = absoluteExpirationInSeconds <= 0
            ? _cacheSettings.DefaultAbsoluteExpirationInSeconds
            : absoluteExpirationInSeconds;

        _ConfigureCache(slidingExpirationInSeconds, absoluteExpirationInSeconds);

        _cache.Set(key, byteValue, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(absoluteExpirationInSeconds),
            SlidingExpiration = TimeSpan.FromSeconds(slidingExpirationInSeconds)
        });
    }

    /// <summary>
    /// Updates an existing cache entry.
    /// </summary>
    public async Task Update<T>(string key, T value, int slidingExpirationInSeconds = 0,
        int absoluteExpirationInSeconds = 0)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        await _cache.RemoveAsync(key);
        await SetAsync(key, value, slidingExpirationInSeconds, absoluteExpirationInSeconds);
    }

    /// <summary>
    /// Increments a cache value, useful for rate limiting.
    /// </summary>
    public async Task<int> IncrementAsync(string key, TimeSpan expiry)
    {
        int? value = await GetAsync<int>(key); // Nullable int
        var newValue = (value ?? 0) + 1; // Default to 0 if null, then increment

        await SetAsync(key, newValue, (int)expiry.TotalSeconds, (int)expiry.TotalSeconds);
        return newValue;
    }
    /// <summary>
    /// Tries to retrieve a cache value safely.
    /// </summary>
    public async Task<(bool Found, T Value)> TryGetAsync<T>(string key)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        var data = await _cache.GetAsync(key);
        if (data == null) return (false, default!);

        var jsonString = System.Text.Encoding.UTF8.GetString(data);
        try
        {
            T? value = JsonSerializer.Deserialize<T>(jsonString);
            return value == null ? (false, default!) : (true, value);
        }
        catch
        {
            // If direct deserialization fails, try deserializing from a serialized string
            if (typeof(T) == typeof(string))
                return (true, (T)(object)jsonString);
            return (false, default!);
        }
    }

    /// <summary>
    /// Tries to set a cache value only if it does not exist.
    /// </summary>
    public async Task<bool> TrySetAsync<T>(string key, T value, int slidingExpiration = 0,
        int absoluteExpiration = 0)
    {
        T? existing = await GetAsync<T>(key);
        if (existing != null) return false;

        await SetAsync(key, value, slidingExpiration, absoluteExpiration);
        return true;
    }

    /// <summary>
    /// Checks if a cache key exists.
    /// </summary>
    public async Task<bool> ExistsAsync(string key)
    {
        var data = await _cache.GetAsync(key);
        return data != null;
    }


    /// <summary>
    /// Extends the expiration time of an existing cache entry.
    /// </summary>
    public async Task<bool> ExtendExpirationAsync(string key, int extraSeconds)
    {
        if (string.IsNullOrEmpty(key))
            throw new ArgumentNullException(nameof(key));

        var data = await _cache.GetAsync(key);
        if (data == null)
            return false; // Key doesn't exist

        var cacheOptions = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(extraSeconds)
        };

        await _cache.SetAsync(key, data, cacheOptions);
        return true; // Successfully extended expiration
    }


}