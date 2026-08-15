using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Core.Common.DTO.Response;

namespace Core.Base;

public class BaseController : ControllerBase
{

    protected ActionResult ResolveActionResult(BaseResponse<object?> response)
    {
        ObjectResult result = response.Code switch
        {
            "200" => StatusCode(StatusCodes.Status200OK, response),
            "201" => StatusCode(StatusCodes.Status201Created, response),
            "404" => StatusCode(StatusCodes.Status404NotFound, response),
            "502" => StatusCode(StatusCodes.Status502BadGateway, response),
            "401" => StatusCode(StatusCodes.Status401Unauthorized, response),
            "400" => StatusCode(StatusCodes.Status400BadRequest, response),
            "409" => StatusCode(StatusCodes.Status409Conflict, response),
            "422" => StatusCode(StatusCodes.Status422UnprocessableEntity, response),
            "403" => StatusCode(StatusCodes.Status403Forbidden, response),
            "204" => StatusCode(StatusCodes.Status204NoContent, response),
            "100" => StatusCode(StatusCodes.Status100Continue, response),
            _ => StatusCode(StatusCodes.Status500InternalServerError, response)
        };
        return result;
    }

    protected Guid GetCurrentUserId()
    {
        try
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(userIdStr, out Guid userId) ? userId : Guid.Empty;
        }
        catch
        {
            throw new InvalidOperationException("Invalid token: could not parse user id!");
        }
    }



}