using System.Data;
using Core.Common.Settings;
using Core.Implementations.cache;
using Core.Interfaces.cache;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StackExchange.Redis;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("GeolocatorDb") ?? throw new InvalidOperationException("Connection string 'GeolocatorDb' was not found.");
        // services.AddDbContext<AppDbContext>(options => AppDbContext.Configure(options, connectionString));


        return services;
    }
    public static IServiceCollection ConfigureDapper(this IServiceCollection services, string serviceDbConnection, string serviceDbCommandText, IConfiguration configuration)
    {
        services.AddScoped<IDbConnection>(sp =>
       {
           var connectionString = configuration.GetConnectionString(serviceDbConnection);
           var connection = new NpgsqlConnection(connectionString);
           connection.Open();
           // Set search path for this connection
           using NpgsqlCommand cmd = connection.CreateCommand();
           cmd.CommandText = configuration[serviceDbCommandText.Trim()];
           cmd.ExecuteNonQuery();
           return connection;
       });
        return services;
    }

    public static IServiceCollection ConfigureRedisDistributedCache(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RedisSettings>(configuration.GetSection(nameof(RedisSettings)));
        services.Configure<CacheSettings>(configuration.GetSection(nameof(CacheSettings)));
        services.Configure<RateLimitSettings>(configuration.GetSection(nameof(RateLimitSettings)));

        RedisSettings? redisSettings = configuration.GetSection(nameof(RedisSettings)).Get<RedisSettings>();
        var redisConnectionString = redisSettings?.ConnectionString;

        if (!string.IsNullOrEmpty(redisConnectionString))
        {
            try
            {
                // Use your working Redis connection method
                IConnectionMultiplexer connectionMultiplexer = RedisConfig.ConnectToRedisV2(redisConnectionString);
                services.AddSingleton<IConnectionMultiplexer>(connectionMultiplexer);

                // Register IDatabase for direct Redis operations
                services.AddSingleton<IDatabase>(sp => sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase());

                // Register IDistributedCache using the working connection
                services.AddSingleton<IDistributedCache>(sp =>
                {
                    IConnectionMultiplexer multiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
                    return new RedisCache(new RedisCacheOptions
                    {
                        ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer),
                        InstanceName = redisSettings?.InstanceName
                    });
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Redis connection failed: {ex.Message}. Using in-memory cache.");
                services.AddDistributedMemoryCache();
            }
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        services.AddScoped<ICacheService, CacheService>();
        return services;
    }
}
