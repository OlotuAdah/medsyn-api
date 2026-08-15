
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using Core.Base;
using Core.Common.Constants;
using Core.Common.DTO.Response;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Core.Middlewares;

public class GlobalExceptionHandlingMiddleware(RequestDelegate next, ILogger<GlobalExceptionHandlingMiddleware> logger, bool isDevEnv)
{
    private readonly RequestDelegate _next = next;
    private readonly ILogger<GlobalExceptionHandlingMiddleware> _logger = logger;

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            BaseHandler.LogAppException(_logger, ex);
            // Handle the exception and generate an appropriate response
            await HandleExceptionAsync(isDevEnv, context, ex);
        }
    }
    private static async Task HandleExceptionAsync(bool isDevEnv, HttpContext context, Exception exception)
    {
        context.Response.ContentType = AppConstants.MediaTypeJson;
        var response = new BaseResponse<object?>
        {
            Code = "Error",
            Data = null,
            Message = "An unexpected error occurred."
        };
        // Set appropriate status code based on exception type
        context.Response.StatusCode = exception switch
        {
            ArgumentException => (int)HttpStatusCode.BadRequest,
            KeyNotFoundException => (int)HttpStatusCode.NotFound,
            UnauthorizedAccessException => (int)HttpStatusCode.Unauthorized,
            ValidationException => (int)HttpStatusCode.BadRequest,
            InvalidOperationException => (int)HttpStatusCode.BadRequest,
            // Add more exception types as needed
            _ => (int)HttpStatusCode.InternalServerError
        };
        // In development, include more details
        response.Code = context.Response.StatusCode.ToString();
        response.Message = exception.Message.Contains(AppConstants.ObjectRerNotSetToInstanceOfObject) ? AppConstants.ClientMessageOnGlobalException : exception.Message;
        if (isDevEnv)
        {
            if (exception.StackTrace != null)
            {
                response.Message += $"\nStack Trace: {exception.StackTrace}";
            }
        }
        var result = JsonSerializer.Serialize(response);
        await context.Response.WriteAsync(result);
    }
}

public static class ExceptionHandlingMiddlewareExtensions
{
    public static IApplicationBuilder UseGlobalExceptionHandler(this IApplicationBuilder app, bool isDevEnv)
    {
        return app.UseMiddleware<GlobalExceptionHandlingMiddleware>(isDevEnv);
    }
}

