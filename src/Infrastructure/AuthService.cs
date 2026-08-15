using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MedSync.Infrastructure;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "MedSync";
    public string Audience { get; set; } = "MedSync.Client";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    MedSyncDbContext db,
    ICurrentUser currentUser,
    IOptions<JwtOptions> options) : IAuthService
{
    private readonly JwtOptions _jwt = options.Value;

    public async Task<TokenResponse> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await userManager.FindByEmailAsync(email) is not null)
            throw new MedSyncException("An account with this email already exists.", 409, "email_exists");

        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), PhoneNumber = request.PhoneNumber };
        var result = await userManager.CreateAsync(user, request.Password);
        ThrowIdentityErrors(result);
        await EnsureRoleAsync(Roles.Patient);
        await userManager.AddToRoleAsync(user, Roles.Patient);

        db.Patients.Add(new Patient
        {
            UserId = user.Id,
            MedSyncNumber = $"MS-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            FirstName = user.FirstName,
            LastName = user.LastName,
            DateOfBirth = request.DateOfBirth,
            Sex = request.Sex,
            PhoneNumber = request.PhoneNumber,
            Email = email
        });
        await AddAuditAsync("Patient.Registered", nameof(Patient), null, user.Id, ct);
        return await IssueTokensAsync(user, null, null, [Roles.Patient], null, ct);
    }

    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null || !user.IsActive || !await userManager.CheckPasswordAsync(user, request.Password))
            throw new MedSyncException("Invalid email or password.", 401, "invalid_credentials");

        Guid? organizationId = null;
        Guid? hospitalId = null;
        IReadOnlyList<string> roles;
        var memberships = await db.UserMemberships.IgnoreQueryFilters().Where(x => x.UserId == user.Id && x.IsActive).ToListAsync(ct);
        if (memberships.Count > 0)
        {
            var membership = request.OrganizationId.HasValue
                ? memberships.SingleOrDefault(x => x.OrganizationId == request.OrganizationId.Value)
                : memberships.Count == 1 ? memberships[0] : null;
            if (membership is null)
                throw new MedSyncException("Select a valid organization for this account.", 400, "organization_required");
            organizationId = membership.OrganizationId;
            hospitalId = membership.HospitalId;
            roles = ParseRoles(membership.RolesCsv);
        }
        else
        {
            roles = (await userManager.GetRolesAsync(user)).ToArray();
        }
        return await IssueTokensAsync(user, organizationId, hospitalId, roles, null, ct);
    }

    public async Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = Hash(request.RefreshToken);
        var record = await db.RefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == hash, ct)
            ?? throw new MedSyncException("Invalid refresh token.", 401, "invalid_refresh_token");
        if (record.RevokedAtUtc.HasValue)
        {
            await RevokeFamilyAsync(record.FamilyId, ct);
            throw new MedSyncException("Refresh token reuse detected. The token family has been revoked.", 401, "refresh_reuse");
        }
        if (record.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new MedSyncException("Refresh token has expired.", 401, "refresh_expired");
        var user = await userManager.FindByIdAsync(record.UserId.ToString()) ?? throw new MedSyncException("User no longer exists.", 401);
        record.RevokedAtUtc = DateTimeOffset.UtcNow;
        return await IssueTokensAsync(user, record.OrganizationId, record.HospitalId, ParseRoles(record.RolesCsv), record, ct);
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = Hash(request.RefreshToken);
        var record = await db.RefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (record is not null && !record.RevokedAtUtc.HasValue)
        {
            record.RevokedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString()) ?? throw new MedSyncException("User not found.", 404);
        ThrowIdentityErrors(await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword));
        await RevokeUserTokensAsync(user.Id, ct);
    }

    public async Task<UserProfile> GetProfileAsync(CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString()) ?? throw new MedSyncException("User not found.", 404);
        return Profile(user, currentUser.OrganizationId, currentUser.HospitalId, currentUser.Roles.ToArray());
    }

    private async Task<TokenResponse> IssueTokensAsync(ApplicationUser user, Guid? organizationId, Guid? hospitalId, IReadOnlyList<string> roles, RefreshTokenRecord? replaced, CancellationToken ct)
    {
        if (Encoding.UTF8.GetByteCount(_jwt.SigningKey) < 32)
            throw new InvalidOperationException("JWT signing key must contain at least 32 bytes.");
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(_jwt.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Name, $"{user.FirstName} {user.LastName}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (organizationId.HasValue) claims.Add(new Claim("organization_id", organizationId.Value.ToString()));
        if (hospitalId.HasValue) claims.Add(new Claim("hospital_id", hospitalId.Value.ToString()));
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(_jwt.Issuer, _jwt.Audience, claims, now.UtcDateTime, expires.UtcDateTime, credentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);
        var rawRefresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var refresh = new RefreshTokenRecord
        {
            UserId = user.Id,
            TokenHash = Hash(rawRefresh),
            FamilyId = replaced?.FamilyId ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            HospitalId = hospitalId,
            RolesCsv = string.Join(',', roles),
            ExpiresAtUtc = now.AddDays(_jwt.RefreshTokenDays)
        };
        db.RefreshTokens.Add(refresh);
        if (replaced is not null) replaced.ReplacedByTokenId = refresh.Id;
        await db.SaveChangesAsync(ct);
        return new TokenResponse(accessToken, rawRefresh, expires, Profile(user, organizationId, hospitalId, roles));
    }

    private async Task EnsureRoleAsync(string role)
    {
        if (!await db.Roles.AnyAsync(x => x.Name == role))
            db.Roles.Add(new IdentityRole<Guid>(role) { Id = Guid.NewGuid(), NormalizedName = role.ToUpperInvariant() });
        await db.SaveChangesAsync();
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken ct)
    {
        var tokens = await db.RefreshTokens.Where(x => x.FamilyId == familyId && !x.RevokedAtUtc.HasValue).ToListAsync(ct);
        foreach (var token in tokens) token.RevokedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task RevokeUserTokensAsync(Guid userId, CancellationToken ct)
    {
        var tokens = await db.RefreshTokens.Where(x => x.UserId == userId && !x.RevokedAtUtc.HasValue).ToListAsync(ct);
        foreach (var token in tokens) token.RevokedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private Task AddAuditAsync(string action, string entityType, Guid? entityId, Guid userId, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent { UserId = userId, Action = action, EntityType = entityType, EntityId = entityId, CorrelationId = currentUser.CorrelationId });
        return db.SaveChangesAsync(ct);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static IReadOnlyList<string> ParseRoles(string csv) => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static UserProfile Profile(ApplicationUser user, Guid? org, Guid? hospital, IReadOnlyList<string> roles) => new(user.Id, user.Email ?? string.Empty, $"{user.FirstName} {user.LastName}", org, hospital, roles);
    private static void ThrowIdentityErrors(IdentityResult result)
    {
        if (!result.Succeeded) throw new MedSyncException(string.Join("; ", result.Errors.Select(x => x.Description)), 400, "identity_validation");
    }
}
