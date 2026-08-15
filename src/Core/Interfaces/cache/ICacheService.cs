namespace Core.Interfaces.cache;

public interface ICacheService
{
    /// <summary>
    /// Removes a cache entry by key.
    /// </summary>
    /// <param name="key">The cache key to remove.</param>
    Task RemoveAsync(string key);

    /// <summary>
    /// Refreshes a cache entry to reset its expiration time.
    /// </summary>
    /// <param name="key">The cache key to refresh.</param>
    Task RefreshAsync(string key);

    /// <summary>
    /// Retrieves a cached item asynchronously.
    /// </summary>
    /// <typeparam name="T">The type of the cached object.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <returns>The cached item or default(T) if not found.</returns>
    Task<T> GetAsync<T>(string key);

    /// <summary>
    /// Retrieves a cached item synchronously.
    /// </summary>
    /// <typeparam name="T">The type of the cached object.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <returns>The cached item or default(T) if not found.</returns>
    T Get<T>(string key);

    /// <summary>
    /// Sets an item in cache with default expiration settings.
    /// </summary>
    /// <typeparam name="T">The type of the object to store.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="lifeSpanInMinutes">The cache lifespan in minutes.</param>
    Task SetItemAsync<T>(string key, T value, int lifeSpanInMinutes = 0);

    /// <summary>
    /// Sets a cache entry asynchronously with expiration settings.
    /// </summary>
    /// <typeparam name="T">The type of the object to store.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="slidingExpirationInSeconds">Sliding expiration time in seconds.</param>
    /// <param name="absoluteExpirationInSeconds">Absolute expiration time in seconds.</param>
    Task SetAsync<T>(string key, T value, int slidingExpirationInSeconds = 0, int absoluteExpirationInSeconds = 0);

    /// <summary>
    /// Updates an existing cache entry.
    /// </summary>
    /// <typeparam name="T">The type of the object to update.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The new value.</param>
    /// <param name="slidingExpirationInSeconds">Sliding expiration time in seconds.</param>
    /// <param name="absoluteExpirationInSeconds">Absolute expiration time in seconds.</param>
    Task Update<T>(string key, T value, int slidingExpirationInSeconds = 0, int absoluteExpirationInSeconds = 0);

    /// <summary>
    /// Increments a numeric value in the cache (useful for rate limiting).
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="expiry">The expiration time for the cache entry.</param>
    /// <returns>The updated incremented value.</returns>
    Task<int> IncrementAsync(string key, TimeSpan expiry);

    /// <summary>
    /// Attempts to retrieve a cache value safely.
    /// </summary>
    /// <typeparam name="T">The type of the cached object.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <returns>A tuple indicating whether the value was found and the retrieved value.</returns>
    Task<(bool Found, T Value)> TryGetAsync<T>(string key);

    /// <summary>
    /// Tries to set a cache value only if it does not exist.
    /// </summary>
    /// <typeparam name="T">The type of the object to store.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The value to store.</param>
    /// <param name="slidingExpiration">Sliding expiration time in seconds.</param>
    /// <param name="absoluteExpiration">Absolute expiration time in seconds.</param>
    /// <returns>True if the value was set, false if the key already exists.</returns>
    Task<bool> TrySetAsync<T>(string key, T value, int slidingExpiration = 0, int absoluteExpiration = 0);

    /// <summary>
    /// Checks if a cache key exists.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <returns>True if the key exists, otherwise false.</returns>
    Task<bool> ExistsAsync(string key);

    /// <summary>
    /// Extends the expiration time of an existing cache entry.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="extraSeconds">Additional expiration time in seconds.</param>
    /// <returns>True if the expiration was extended, otherwise false.</returns>
    Task<bool> ExtendExpirationAsync(string key, int extraSeconds);
}