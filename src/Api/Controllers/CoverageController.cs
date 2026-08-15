using Core.Base;
using Core.Common.Constants;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route($"{AppConstants.ApiV1RoutePrefix}/coverage")]
public class CoverageController : BaseController
{
    [HttpGet]
    public ActionResult GetCoverage()
    {
        return ResolveActionResult(BaseHandler.HandleResponse<object>("endpoint is working!", "200", "Success")!);
    }

}
