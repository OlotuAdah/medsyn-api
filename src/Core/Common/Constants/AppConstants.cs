namespace Core.Common.Constants;

public class AppConstants
{
    public const string ApiV1RoutePrefix = "api/v1";
    public const string ApiV2RoutePrefix = "api/v2";

    //Database connection strings
    public const string DefaultConnection = "DefaultConnection";
    public const string GeolocationServiceConnection = "GeolocationServiceDbConnection";
    public const string GeolocationServiceDbCommandText = "GeolocationServiceDbCommandText";

    //Common messages
    public const string Forbidden = "Your access to this resource is forbidden!";
    public const string MediaTypeJson = "application/json";

    // Error messages
    public const string ObjectRerNotSetToInstanceOfObject = "Object reference not set";
    public const string ClientMessageOnGlobalException = "E18: Oops! This error is on us. Please try again later.";

    //Auth
    public const string RefreshToken = "refresh_token";
    public const string AccessToken = "access_token";
    public const string Bearer = "Bearer";

    //Swagger
    public const string SwaggerBearerSecurityDefinitionName = "Bearer";
    public const string SwaggerBearerSecurityScheme = "bearer";
    public const string SwaggerBearerFormat = "JWT";
    public const string GeolocationServiceDesc = "FBB Geolocation Service";
    public const string GeolocationServiceSwaggerDescription = "Geolocation Service API Documentation";

    public const string SwaggerApiKeySecurityDefinitionName = "ApiKey";
    public const string SwaggerApiKeyHeaderName = "X-API-KEY";

    public const string SwaggerAppIdSecurityDefinitionName = "AppId";
    public const string SwaggerAppIdHeaderName = "X-APP-ID";


}
