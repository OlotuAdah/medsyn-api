using MediatR;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/organizations"), Authorize(Roles = Roles.SystemAdmin)]
public sealed class OrganizationsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<Organization>> Create(CreateOrganizationRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new CreateOrganizationCommand(request), ct);
        return Created($"/api/v1/organizations/{result.Id}", result);
    }
}

[ApiController, Route("api/v1/hospitals/{hospitalId:guid}/staff"), Authorize(Roles = $"{Roles.HospitalAdmin},{Roles.SystemAdmin}")]
public sealed class StaffController(ISender sender) : ControllerBase
{
    [HttpPost("invitations")]
    public async Task<ActionResult<UserProfile>> Invite(Guid hospitalId, InviteStaffRequest request, CancellationToken ct) =>
        Created(string.Empty, await sender.Send(new InviteStaffCommand(hospitalId, request), ct));
}
