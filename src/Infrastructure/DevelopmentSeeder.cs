using MedSync.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedSync.Infrastructure;

public static class DevelopmentSeeder
{
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IConfiguration configuration, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedSyncDbContext>();
        await db.Database.MigrateAsync(ct);
        if (!configuration.GetValue("Seed:Enabled", false)) return;
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { Roles.Patient, Roles.Doctor, Roles.Cashier, Roles.Pharmacy, Roles.Laboratory, Roles.HospitalAdmin, Roles.SystemAdmin, Roles.GovernmentReviewer })
            if (!await roleManager.RoleExistsAsync(role)) await roleManager.CreateAsync(new IdentityRole<Guid>(role));

        var gov = await db.Organizations.SingleOrDefaultAsync(x => x.Code == "NPA", ct);
        if (gov is null)
        {
            gov = new Organization { Name = "National Price Authority", Code = "NPA", Type = OrganizationType.GovernmentAgency };
            db.Organizations.Add(gov);
        }
        var hospitalOrg = await db.Organizations.SingleOrDefaultAsync(x => x.Code == "FMC-ABJ", ct);
        if (hospitalOrg is null)
        {
            hospitalOrg = new Organization { Name = "Federal Medical Centre Abuja", Code = "FMC-ABJ", Type = OrganizationType.Hospital };
            db.Organizations.Add(hospitalOrg);
        }
        var hospital = await db.Hospitals.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Code == "FMC-ABJ", ct);
        if (hospital is null)
        {
            hospital = new Hospital { OrganizationId = hospitalOrg.Id, Name = "Federal Medical Centre, Abuja", Code = "FMC-ABJ", StateCode = "FCT", Level = FacilityLevel.Tertiary };
            db.Hospitals.Add(hospital);
        }
        await db.SaveChangesAsync(ct);

        var password = configuration["Seed:Password"] ?? "MedSync-Dev-2026!";
        await EnsureUser("admin@medsync.local", "System", "Admin", password, Roles.SystemAdmin, null, null, userManager, db, ct);
        await EnsureUser("government@medsync.local", "Government", "Reviewer", password, null, gov.Id, null, userManager, db, ct, Roles.GovernmentReviewer);
        await EnsureUser("doctor@medsync.local", "Adah", "Doctor", password, null, hospitalOrg.Id, hospital.Id, userManager, db, ct, Roles.Doctor);
        await EnsureUser("cashier@medsync.local", "Ngozi", "Cashier", password, null, hospitalOrg.Id, hospital.Id, userManager, db, ct, Roles.Cashier);
        await EnsureUser("pharmacy@medsync.local", "Ibrahim", "Pharmacist", password, null, hospitalOrg.Id, hospital.Id, userManager, db, ct, Roles.Pharmacy);
        await EnsureUser("lab@medsync.local", "Mariam", "Laboratory", password, null, hospitalOrg.Id, hospital.Id, userManager, db, ct, Roles.Laboratory);
        await EnsureUser("hospitaladmin@medsync.local", "Grace", "Administrator", password, null, hospitalOrg.Id, hospital.Id, userManager, db, ct, Roles.HospitalAdmin);

        if (!await db.CatalogueItems.AnyAsync(ct))
        {
            var amoxicillin = new CatalogueItem { NationalCode = "NDC-000214", Name = "Amoxicillin 500mg", GenericName = "Amoxicillin", Strength = "500mg", Form = "Capsule", Category = "Medicine", Unit = "capsule" };
            var ceftriaxone = new CatalogueItem { NationalCode = "NDC-001830", Name = "Ceftriaxone 1g", GenericName = "Ceftriaxone", Strength = "1g", Form = "Vial", Category = "Medicine", Unit = "vial" };
            var ivSet = new CatalogueItem { NationalCode = "NDC-002104", Name = "IV giving set", Category = "Medical supply", Unit = "set" };
            db.CatalogueItems.AddRange(amoxicillin, ceftriaxone, ivSet);
            var now = DateTimeOffset.UtcNow.AddDays(-30);
            db.PriceBands.AddRange(
                new PriceBand { CatalogueItemId = amoxicillin.Id, StateCode = "FCT", FacilityLevel = FacilityLevel.Tertiary, MinimumAmountMinor = 12000, ReferenceAmountMinor = 15000, MaximumAmountMinor = 18000, EffectiveFromUtc = now, Status = PriceBandStatus.Published, CreatedByUserId = Guid.Empty, PublishedByUserId = Guid.Empty, PublishedAtUtc = now },
                new PriceBand { CatalogueItemId = ceftriaxone.Id, StateCode = "FCT", FacilityLevel = FacilityLevel.Tertiary, MinimumAmountMinor = 380000, ReferenceAmountMinor = 450000, MaximumAmountMinor = 520000, EffectiveFromUtc = now, Status = PriceBandStatus.Published, CreatedByUserId = Guid.Empty, PublishedByUserId = Guid.Empty, PublishedAtUtc = now },
                new PriceBand { CatalogueItemId = ivSet.Id, StateCode = "FCT", FacilityLevel = FacilityLevel.Tertiary, MinimumAmountMinor = 85000, ReferenceAmountMinor = 100000, MaximumAmountMinor = 120000, EffectiveFromUtc = now, Status = PriceBandStatus.Published, CreatedByUserId = Guid.Empty, PublishedByUserId = Guid.Empty, PublishedAtUtc = now });
            db.InventoryBatches.AddRange(
                new InventoryBatch { CatalogueItemId = amoxicillin.Id, BatchNumber = "AMX-DEV-01", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), QuantityOnHand = 1000, OrganizationId = hospitalOrg.Id, HospitalId = hospital.Id },
                new InventoryBatch { CatalogueItemId = ceftriaxone.Id, BatchNumber = "CEF-DEV-01", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), QuantityOnHand = 100, OrganizationId = hospitalOrg.Id, HospitalId = hospital.Id },
                new InventoryBatch { CatalogueItemId = ivSet.Id, BatchNumber = "IVS-DEV-01", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)), QuantityOnHand = 20, OrganizationId = hospitalOrg.Id, HospitalId = hospital.Id });
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task EnsureUser(string email, string firstName, string lastName, string password, string? identityRole, Guid? organizationId, Guid? hospitalId,
        UserManager<ApplicationUser> users, MedSyncDbContext db, CancellationToken ct, params string[] membershipRoles)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, FirstName = firstName, LastName = lastName };
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(x => x.Description)));
        }
        if (identityRole is not null && !await users.IsInRoleAsync(user, identityRole)) await users.AddToRoleAsync(user, identityRole);
        if (organizationId.HasValue && !await db.UserMemberships.AnyAsync(x => x.UserId == user.Id && x.OrganizationId == organizationId, ct))
        {
            db.UserMemberships.Add(new UserMembership { UserId = user.Id, OrganizationId = organizationId.Value, HospitalId = hospitalId, RolesCsv = string.Join(',', membershipRoles) });
            await db.SaveChangesAsync(ct);
        }
    }
}
