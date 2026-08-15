namespace Core.Common.Settings;

public class RedisSettings
{
    public string ConnectionString { get; set; } = string.Empty;
    public string InstanceName { get; set; } = string.Empty;
    public int DefaultSlidingExpirationInMinutes { get; set; } = 20;
    public int DefaultAbsoluteExpirationInMinutes { get; set; } = 60;
}
