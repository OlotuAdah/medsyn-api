using StackExchange.Redis;

namespace Core.Implementations.cache;

public static class RedisConfig
{
    public static ConnectionMultiplexer ConnectToRedis(string redisUrl)
    {
        var uri = new Uri(redisUrl);

        var config = new ConfigurationOptions
        {
            EndPoints = { { uri.Host, uri.Port } },
            Password = uri.UserInfo.Replace(":", ""), // strips leading ":"
            Ssl = true,
            AbortOnConnectFail = false
        };

        return ConnectionMultiplexer.Connect(config);
    }

    public static IConnectionMultiplexer ConnectToRedisV2(string redisUrl)
    {
        var uri = new Uri(redisUrl);
        var userInfoParts = uri.UserInfo.Split(':');
        if (userInfoParts.Length != 2)
        {
            throw new InvalidOperationException("REDIS_URL is not in the expected format ('redis://user:password@host:port')");
        }

        var configurationOptions = new ConfigurationOptions
        {
            EndPoints = { { uri.Host, uri.Port } },
            Password = userInfoParts[1],
            Ssl = true,
        };
        configurationOptions.CertificateValidation += (sender, cert, chain, errors) => true;
        return ConnectionMultiplexer.Connect(configurationOptions);

    }
}