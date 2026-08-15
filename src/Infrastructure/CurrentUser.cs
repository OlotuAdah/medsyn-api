using System.Security.Claims;
using MedSync.Application;
using Microsoft.AspNetCore.Http;

namespace MedSync.Infrastructure;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();
    public Guid UserId => Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var value) ? value : Guid.Empty;
    public Guid? OrganizationId => Parse("organization_id");
    public Guid? HospitalId => Parse("hospital_id");
    public IReadOnlySet<string> Roles => Principal.FindAll(ClaimTypes.Role).Select(x => x.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public string CorrelationId => accessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
    public bool IsInRole(string role) => Roles.Contains(role);
    private Guid? Parse(string claim) => Guid.TryParse(Principal.FindFirstValue(claim), out var value) ? value : null;
}
