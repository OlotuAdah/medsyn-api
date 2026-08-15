using MedSync.Application;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var known = exception as MedSyncException;
        var status = known?.StatusCode ?? StatusCodes.Status500InternalServerError;
        if (status >= 500) logger.LogError(exception, "Unhandled API exception. CorrelationId: {CorrelationId}", context.TraceIdentifier);
        else logger.LogWarning("API request rejected: {Code}. CorrelationId: {CorrelationId}", known?.Code, context.TraceIdentifier);
        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = known is null ? "An unexpected error occurred." : "The request could not be completed.",
                Detail = known is null ? "Use the correlation ID when contacting support." : known.Message,
                Type = $"https://medsync.example/problems/{known?.Code ?? "internal_error"}",
                Extensions = { ["code"] = known?.Code ?? "internal_error", ["correlationId"] = context.TraceIdentifier }
            },
            Exception = exception
        });
    }
}
