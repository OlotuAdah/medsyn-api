using Core.Common.Constants;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Core.Common.Extension;

public static class SwaggerExtensions
{
    public static IServiceCollection AddSwaggerDocumentation(
        this IServiceCollection services,
        string serviceName,
        string version = "v1")
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc(version, new OpenApiInfo { Title = $"{serviceName}", Version = version });
        });

        return services;
    }

    public static IServiceCollection AddSwaggerWithJwtAuth(
        this IServiceCollection services,
        string serviceName,
        string version = "v1")
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc(version, new OpenApiInfo { Title = $"{serviceName}", Version = version });

            // Define JWT Bearer authentication scheme
            c.AddSecurityDefinition(AppConstants.SwaggerBearerSecurityDefinitionName, new OpenApiSecurityScheme
            {
                Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = AppConstants.SwaggerBearerSecurityScheme,
                BearerFormat = AppConstants.SwaggerBearerFormat
            });

            // Make sure Swagger UI requires a Bearer token specified
            c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecuritySchemeReference(AppConstants.SwaggerBearerSecurityDefinitionName, document, null),
                    []
                }
            });
        });

        return services;
    }

    public static IServiceCollection AddSwaggerWithServiceKey(
        this IServiceCollection services,
        string serviceName,
        string version = "v1")
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc(version, new OpenApiInfo { Title = $"{serviceName}", Version = version });

            // Define API Key authentication scheme
            c.AddSecurityDefinition(AppConstants.SwaggerApiKeySecurityDefinitionName, new OpenApiSecurityScheme
            {
                Description = "API Key authentication. Example: \"X-API-KEY: {apiKey}\"",
                Name = AppConstants.SwaggerApiKeyHeaderName,
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.ApiKey,
                Scheme = "ApiKeyScheme"
            });

            // Make sure Swagger UI requires an API Key
            c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecuritySchemeReference(AppConstants.SwaggerApiKeySecurityDefinitionName, document, null),
                    []
                }
            });
        });

        return services;
    }

    public static IServiceCollection AddSwaggerWithAppIdAndApiKey(
        this IServiceCollection services,
        string serviceName,
        string version = "v1")
    {
        services.AddSwaggerGen(c =>
        {
            c.SwaggerDoc(version, new OpenApiInfo { Title = $"{serviceName}", Version = version });

            // Define API Key authentication scheme
            c.AddSecurityDefinition(AppConstants.SwaggerApiKeySecurityDefinitionName, new OpenApiSecurityScheme
            {
                Description = "API Key authentication. Example: \"X-API-KEY: {apiKey}\"",
                Name = AppConstants.SwaggerApiKeyHeaderName,
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.ApiKey,
                Scheme = "ApiKeyScheme"
            });

            // Define App ID authentication scheme
            c.AddSecurityDefinition(AppConstants.SwaggerAppIdSecurityDefinitionName, new OpenApiSecurityScheme
            {
                Description = "Application ID authentication. Example: \"X-APP-ID: {appId}\"",
                Name = AppConstants.SwaggerAppIdHeaderName,
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.ApiKey,
                Scheme = "AppIdScheme"
            });

            // Make sure Swagger UI requires both API Key and App ID
            c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecuritySchemeReference(AppConstants.SwaggerApiKeySecurityDefinitionName, document, null),
                    []
                },
                {
                    new OpenApiSecuritySchemeReference(AppConstants.SwaggerAppIdSecurityDefinitionName, document, null),
                    []
                }
            });
        });

        return services;
    }

    public static IApplicationBuilder UseSwaggerDocumentation(this IApplicationBuilder app, string serviceName, string version = "v1", bool isDevEnv = false)
    {
        if (!isDevEnv) return app;
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint($"/swagger/{version}/swagger.json", $"{serviceName} {version}");
            c.RoutePrefix = string.Empty;
        });
        return app;
    }
}


