using Core.Common.DTO.Response;
using Microsoft.Extensions.Logging;
namespace Core.Base;

public static class BaseHandler
{
    public static BaseResponse<T> HandleResponse<T>(T data, string Code, string Message) where T : class
    {
        //if data is a string type then assign it to Message else assign to Data
        if (data is string message)
        {
            return new BaseResponse<T> { Message = message, Code = Code, Data = null };
        }
        return new BaseResponse<T> { Data = data, Code = Code, Message = Message };
    }

    public static void LogAppException(ILogger logger, Exception ex)
    {
        logger.LogError(ex, "An exception occurred: {Message}", ex.Message);
    }


}
