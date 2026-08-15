using MediatR;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/complaints"), Authorize(Roles = Roles.Patient)]
public sealed class ComplaintsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<Complaint>> Create(CreateComplaintRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreateComplaintCommand(request), ct));
}

[ApiController, Route("api/v1/reviews"), Authorize(Roles = $"{Roles.HospitalAdmin},{Roles.GovernmentReviewer}")]
public sealed class ReviewsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ReviewCase>>> Get([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetReviewsQuery(page, pageSize), ct));
    [HttpPost("{reviewId:guid}/resolve")]
    public async Task<ActionResult<ReviewCase>> Resolve(Guid reviewId, ResolveReviewRequest request, CancellationToken ct) => Ok(await sender.Send(new ResolveReviewCommand(reviewId, request), ct));
    [HttpGet("{reviewId:guid}/evidence")]
    public async Task<ActionResult<object>> Evidence(Guid reviewId, CancellationToken ct) => Ok(await sender.Send(new GetReviewEvidenceQuery(reviewId), ct));
    [HttpPost("{reviewId:guid}/patient-access"), Authorize(Roles = Roles.HospitalAdmin)]
    public async Task<ActionResult<GovernmentAccessGrant>> GrantAccess(Guid reviewId, GrantPatientAccessRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new GrantPatientAccessCommand(reviewId, request), ct));
}

[ApiController, Route("api/v1/audit-events"), Authorize(Roles = $"{Roles.HospitalAdmin},{Roles.GovernmentReviewer},{Roles.SystemAdmin}")]
public sealed class AuditEventsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditEvent>>> Get([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetAuditEventsQuery(page, pageSize), ct));
}

[ApiController, Route("api/v1/me"), Authorize(Roles = Roles.Patient)]
public sealed class PatientPortalController(ISender sender) : ControllerBase
{
    [HttpGet("care-activity")]
    public async Task<ActionResult<object>> Activity(CancellationToken ct) => Ok(await sender.Send(new GetPatientCareActivityQuery(), ct));
    [HttpGet("invoices")]
    public async Task<ActionResult<PagedResult<Invoice>>> Invoices([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetMyInvoicesQuery(page, pageSize), ct));
    [HttpGet("refunds")]
    public async Task<ActionResult<PagedResult<Refund>>> Refunds([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetMyRefundsQuery(page, pageSize), ct));
}
