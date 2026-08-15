
namespace Core.Common.DTO.Response;

public class BaseResponse<T>
{
    public string Code { get; set; } = string.Empty;
    public T? Data { get; set; }
    public string Message { get; set; } = string.Empty;
}