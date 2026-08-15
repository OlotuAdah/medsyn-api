using MediatR;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/catalogue/items"), Authorize]
public sealed class CatalogueController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<CatalogueItem>>> Get([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        Ok(await sender.Send(new GetCatalogueQuery(search, page, pageSize), ct));
    [HttpPost, Authorize(Roles = $"{Roles.GovernmentReviewer},{Roles.SystemAdmin}")]
    public async Task<ActionResult<CatalogueItem>> Create(CreateCatalogueItemRequest request, CancellationToken ct) =>
        Created(string.Empty, await sender.Send(new CreateCatalogueItemCommand(request), ct));
}

[ApiController, Route("api/v1/government/price-bands"), Authorize(Roles = Roles.GovernmentReviewer)]
public sealed class PriceBandsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<PriceBand>> Create(CreatePriceBandRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreatePriceBandCommand(request), ct));
    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult<PriceBand>> Publish(Guid id, CancellationToken ct) => Ok(await sender.Send(new PublishPriceBandCommand(id), ct));
    [HttpPost("{id:guid}/expire")]
    public async Task<ActionResult<PriceBand>> Expire(Guid id, CancellationToken ct) => Ok(await sender.Send(new ExpirePriceBandCommand(id), ct));
}

[ApiController, Route("api/v1/pricing"), Authorize]
public sealed class PricingController(ISender sender) : ControllerBase
{
    [HttpPost("resolve")]
    public async Task<ActionResult<PriceResolution>> Resolve(ResolvePriceRequest request, CancellationToken ct) => Ok(await sender.Send(new ResolvePriceQuery(request), ct));
}
