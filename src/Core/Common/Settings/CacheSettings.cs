namespace Core.Common.Settings;

public class CacheSettings
{
    public string CacheSchema { get; set; } = string.Empty;
    public string CacheTable { get; set; } = string.Empty;
    public int DefaultSlidingExpirationInSeconds { get; set; }
    public int DefaultAbsoluteExpirationInSeconds { get; set; }
}