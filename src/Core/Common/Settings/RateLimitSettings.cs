namespace Core.Common.Settings;

public class RateLimitSettings
{
    public bool Enabled { get; set; } = true;
    public int WindowSeconds { get; set; } = 60;
    public int MaxRequests { get; set; } = 100;
    public string CounterPrefix { get; set; } = "ratelimit:count";
    public string BlacklistPrefix { get; set; } = "ratelimit:blacklist";
    public int BlacklistTtlMinutes { get; set; } = 0;
    public int RetryAfterSeconds { get; set; } = 60;
    public bool HonorForwardedHeaders { get; set; } = true;
    public int KeyRotationSeconds { get; set; } = 3600;      // rotate every hour
    public int KeyTtlSeconds { get; set; } = 10800;          // keep keys ~3x rotation window
    public string KeyNamespace { get; set; } = "ratelimit:hmac";
    public bool EmitGatewayHeaders { get; set; } = false;    // gateway stamps HMAC headers
    public bool RespectGatewayHeaders { get; set; } = true;  // downstream skips if header + HMAC valid
}



