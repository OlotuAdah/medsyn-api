using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MedSync.Infrastructure;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RefreshTokenRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }
    public Guid FamilyId { get; set; }
    public Guid? OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public required string RolesCsv { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
}

public sealed class MedSyncDbContext(DbContextOptions<MedSyncDbContext> options, ICurrentUser currentUser)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<UserMembership> UserMemberships => Set<UserMembership>();
    public DbSet<GovernmentAccessGrant> GovernmentAccessGrants => Set<GovernmentAccessGrant>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<PatientHospitalRecord> PatientHospitalRecords => Set<PatientHospitalRecord>();
    public DbSet<Encounter> Encounters => Set<Encounter>();
    public DbSet<Diagnosis> Diagnoses => Set<Diagnosis>();
    public DbSet<TestOrder> TestOrders => Set<TestOrder>();
    public DbSet<TestResult> TestResults => Set<TestResult>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionLine> PrescriptionLines => Set<PrescriptionLine>();
    public DbSet<CatalogueItem> CatalogueItems => Set<CatalogueItem>();
    public DbSet<PriceBand> PriceBands => Set<PriceBand>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<PriceExceptionRequest> PriceExceptionRequests => Set<PriceExceptionRequest>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<InventoryBatch> InventoryBatches => Set<InventoryBatch>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();
    public DbSet<Dispense> Dispenses => Set<Dispense>();
    public DbSet<DispenseLine> DispenseLines => Set<DispenseLine>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<RuleFinding> RuleFindings => Set<RuleFinding>();
    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();
    public DbSet<ReviewCase> ReviewCases => Set<ReviewCase>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<RefreshTokenRecord> RefreshTokens => Set<RefreshTokenRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("medsync");

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (typeof(Entity).IsAssignableFrom(entityType.ClrType))
                builder.Entity(entityType.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
        }

        builder.Entity<Organization>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<Hospital>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<UserMembership>().HasIndex(x => new { x.UserId, x.OrganizationId, x.HospitalId }).IsUnique();
        builder.Entity<Patient>().HasIndex(x => x.MedSyncNumber).IsUnique();
        builder.Entity<PatientHospitalRecord>().HasIndex(x => new { x.HospitalId, x.MedicalRecordNumber }).IsUnique();
        builder.Entity<CatalogueItem>().HasIndex(x => x.NationalCode).IsUnique();
        builder.Entity<Payment>().HasIndex(x => new { x.HospitalId, x.ExternalReference }).IsUnique();
        builder.Entity<InventoryBatch>().HasIndex(x => new { x.HospitalId, x.CatalogueItemId, x.BatchNumber }).IsUnique();
        builder.Entity<InventoryBatch>().Property(x => x.Version).IsConcurrencyToken();
        builder.Entity<RiskAssessment>().HasIndex(x => x.CorrelationId).IsUnique();
        builder.Entity<OutboxMessage>().HasIndex(x => new { x.Status, x.AvailableAtUtc });
        builder.Entity<RefreshTokenRecord>().HasIndex(x => x.TokenHash).IsUnique();

        builder.Entity<Prescription>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Invoice>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Dispense>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.DispenseId).OnDelete(DeleteBehavior.Restrict);

        ConfigureHospitalFilter<PatientHospitalRecord>(builder);
        ConfigureHospitalFilter<Encounter>(builder);
        ConfigureHospitalFilter<Diagnosis>(builder);
        ConfigureHospitalFilter<TestOrder>(builder);
        ConfigureHospitalFilter<TestResult>(builder);
        ConfigureHospitalFilter<Prescription>(builder);
        ConfigureHospitalFilter<PrescriptionLine>(builder);
        ConfigureHospitalFilter<Invoice>(builder);
        ConfigureHospitalFilter<InvoiceLine>(builder);
        ConfigureHospitalFilter<PriceExceptionRequest>(builder);
        ConfigureHospitalFilter<Payment>(builder);
        ConfigureHospitalFilter<PaymentAllocation>(builder);
        ConfigureHospitalFilter<InventoryBatch>(builder);
        ConfigureHospitalFilter<StockTransaction>(builder);
        ConfigureHospitalFilter<Dispense>(builder);
        ConfigureHospitalFilter<DispenseLine>(builder);
        ConfigureHospitalFilter<CreditNote>(builder);
        ConfigureHospitalFilter<Refund>(builder);

        foreach (var property in builder.Model.GetEntityTypes().SelectMany(x => x.GetProperties()).Where(x => x.ClrType.IsEnum))
            property.SetProviderClrType(typeof(string));
    }

    private void ConfigureHospitalFilter<T>(ModelBuilder builder) where T : HospitalEntity =>
        builder.Entity<T>().HasQueryFilter(x => currentUser.HospitalId == null || x.HospitalId == currentUser.HospitalId);

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("MedSync records cannot be hard-deleted.");
            if (entry.Entity is AuditEvent && entry.State == EntityState.Modified)
                throw new InvalidOperationException("Audit events are append-only and cannot be modified.");
            if (entry.Entity is PriceBand priceBand && entry.State == EntityState.Modified)
            {
                var originalStatus = entry.OriginalValues.GetValue<PriceBandStatus>(nameof(PriceBand.Status));
                if (originalStatus != PriceBandStatus.Draft)
                {
                    var allowed = new HashSet<string> { nameof(PriceBand.Status), nameof(PriceBand.EffectiveToUtc), nameof(Entity.UpdatedAtUtc) };
                    if (entry.Properties.Any(property => property.IsModified && !allowed.Contains(property.Metadata.Name)) || priceBand.Status != PriceBandStatus.Expired)
                        throw new InvalidOperationException("Published price-band versions are immutable except for prospective expiration.");
                }
            }
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAtUtc = now;
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}

public sealed class MedSyncDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<MedSyncDbContext>
{
    public MedSyncDbContext CreateDbContext(string[] args)
    {
        var workingDirectory = Directory.GetCurrentDirectory();
        var apiDirectory = File.Exists(Path.Combine(workingDirectory, "src", "Api", "appsettings.json"))
            ? Path.Combine(workingDirectory, "src", "Api")
            : workingDirectory;
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Development";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connectionString = configuration.GetConnectionString("MedSync")
            ?? throw new InvalidOperationException("ConnectionStrings:MedSync is required for EF Core design-time operations.");
        var options = new DbContextOptionsBuilder<MedSyncDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new MedSyncDbContext(options, SystemCurrentUser.Instance);
    }
}

internal sealed class SystemCurrentUser : ICurrentUser
{
    public static SystemCurrentUser Instance { get; } = new();
    public Guid UserId => Guid.Empty;
    public Guid? OrganizationId => null;
    public Guid? HospitalId => null;
    public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
    public string CorrelationId => "system";
    public bool IsInRole(string role) => false;
}
