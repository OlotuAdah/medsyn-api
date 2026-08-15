using FluentAssertions;
using MedSync.Application;
using MedSync.Domain;
using MedSync.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace UnitTests;

public sealed class CoreWorkflowTests
{
    [Fact]
    public async Task Price_resolution_uses_the_most_specific_effective_band()
    {
        var user = TestUser.System();
        await using var db = Context(user);
        var org = Guid.NewGuid();
        var hospital = new Hospital { OrganizationId = org, Name = "FMC", Code = "FMC", StateCode = "FCT", Level = FacilityLevel.Tertiary };
        var item = new CatalogueItem { NationalCode = "MED-1", Name = "Medicine", Category = "Medicine", Unit = "unit" };
        db.AddRange(hospital, item,
            Band(item.Id, null, FacilityLevel.Any, 100),
            Band(item.Id, "FCT", FacilityLevel.Any, 200),
            Band(item.Id, "FCT", FacilityLevel.Tertiary, 300));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = new MedSyncService(db, user, null!);

        var result = await service.ResolvePriceAsync(new ResolvePriceRequest(item.Id, hospital.Id, null, DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);

        result.ReferenceAmountMinor.Should().Be(300);
    }

    [Fact]
    public async Task Prescriber_cannot_invoice_the_same_encounter()
    {
        var org = Guid.NewGuid();
        var hospital = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var user = new TestUser(actor, org, hospital, new HashSet<string> { Roles.Cashier });
        await using var db = Context(user);
        var encounter = new Encounter { PatientId = Guid.NewGuid(), DoctorUserId = actor, Reason = "Care", OrganizationId = org, HospitalId = hospital };
        var prescription = new Prescription { EncounterId = encounter.Id, PrescribedByUserId = actor, Status = PrescriptionStatus.Submitted, OrganizationId = org, HospitalId = hospital };
        prescription.Lines.Add(new PrescriptionLine { PrescriptionId = prescription.Id, CatalogueItemId = Guid.NewGuid(), Quantity = 1, Directions = "Once", OrganizationId = org, HospitalId = hospital });
        db.AddRange(encounter, prescription);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = new MedSyncService(db, user, null!);

        var action = () => service.CreateInvoiceAsync(prescription.Id, new CreateInvoiceRequest([new InvoiceItemPriceRequest(prescription.Lines[0].Id, 100, null)]), TestContext.Current.CancellationToken);

        var exception = await action.Should().ThrowAsync<MedSyncException>();
        exception.Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task Final_partial_dispense_creates_exact_credit_and_refund()
    {
        var org = Guid.NewGuid();
        var hospital = Guid.NewGuid();
        var pharmacist = Guid.NewGuid();
        var user = new TestUser(pharmacist, org, hospital, new HashSet<string> { Roles.Pharmacy });
        await using var db = Context(user);
        var itemId = Guid.NewGuid();
        var encounter = new Encounter { PatientId = Guid.NewGuid(), DoctorUserId = Guid.NewGuid(), Reason = "Care", OrganizationId = org, HospitalId = hospital };
        var invoice = new Invoice { PatientId = encounter.PatientId, EncounterId = encounter.Id, PrescriptionId = Guid.NewGuid(), CreatedByUserId = Guid.NewGuid(), Status = InvoiceStatus.Paid, TotalAmountMinor = 3000, PaidAmountMinor = 3000, OrganizationId = org, HospitalId = hospital };
        invoice.Lines.Add(new InvoiceLine { InvoiceId = invoice.Id, PrescriptionLineId = Guid.NewGuid(), CatalogueItemId = itemId, Quantity = 3, UnitAmountMinor = 1000, LineTotalAmountMinor = 3000, PriceBandId = Guid.NewGuid(), ApprovedMaximumMinor = 1200, OrganizationId = org, HospitalId = hospital });
        var batch = new InventoryBatch { CatalogueItemId = itemId, BatchNumber = "B1", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), QuantityOnHand = 10, OrganizationId = org, HospitalId = hospital };
        db.AddRange(encounter, invoice, batch);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var service = new MedSyncService(db, user, null!);

        await service.DispenseInvoiceAsync(invoice.Id, new DispenseInvoiceRequest([new DispenseItemRequest(invoice.Lines[0].Id, batch.Id, 2)], true), TestContext.Current.CancellationToken);

        (await db.Refunds.SingleAsync(TestContext.Current.CancellationToken)).AmountMinor.Should().Be(1000);
        (await db.CreditNotes.SingleAsync(TestContext.Current.CancellationToken)).AmountMinor.Should().Be(1000);
        (await db.InventoryBatches.SingleAsync(TestContext.Current.CancellationToken)).QuantityOnHand.Should().Be(8);
    }

    [Fact]
    public async Task Hospital_query_filter_hides_other_hospitals_records()
    {
        var databaseName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<MedSyncDbContext>().UseInMemoryDatabase(databaseName).Options;
        await using (var systemDb = new MedSyncDbContext(options, TestUser.System()))
        {
            systemDb.Invoices.AddRange(InvoiceFor(Guid.NewGuid()), InvoiceFor(Guid.NewGuid()));
            await systemDb.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await using var inspection = new MedSyncDbContext(options, TestUser.System());
        var target = await inspection.Invoices.Select(x => x.HospitalId).FirstAsync(TestContext.Current.CancellationToken);
        await using var tenantDb = new MedSyncDbContext(options, new TestUser(Guid.NewGuid(), Guid.NewGuid(), target, new HashSet<string> { Roles.HospitalAdmin }));

        (await tenantDb.Invoices.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    [Fact]
    public async Task Risk_simulator_is_deterministic_and_explicitly_labeled()
    {
        var client = new DeterministicRiskScoringClient();
        var request = new RiskScoreRequest("corr-1", "Invoice", Guid.Parse("11111111-1111-1111-1111-111111111111"), null, null, new Dictionary<string, object?>());
        var first = await client.ScoreAsync(request, TestContext.Current.CancellationToken);
        var second = await client.ScoreAsync(request, TestContext.Current.CancellationToken);
        first.RiskScore.Should().Be(second.RiskScore);
        first.ModelName.Should().Contain("simulator");
        first.Explanation.Should().Contain("not a fraud verdict");
    }

    [Fact]
    public async Task Reusing_a_rotated_refresh_token_revokes_the_token_family()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentUser>(TestUser.System());
        services.AddDbContext<MedSyncDbContext>(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<ApplicationUser>().AddRoles<Microsoft.AspNetCore.Identity.IdentityRole<Guid>>().AddEntityFrameworkStores<MedSyncDbContext>();
        services.Configure<JwtOptions>(options =>
        {
            options.SigningKey = "unit-test-signing-key-that-is-longer-than-thirty-two-bytes";
            options.Issuer = "test";
            options.Audience = "test";
        });
        services.AddScoped<IAuthService, AuthService>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var registered = await auth.RegisterPatientAsync(new RegisterPatientRequest("refresh@example.test", "Patient-Test-2026!", "Test", "Patient", new DateOnly(1990, 1, 1), "Female", null), TestContext.Current.CancellationToken);
        _ = await auth.RefreshAsync(new RefreshRequest(registered.RefreshToken), TestContext.Current.CancellationToken);

        var reuse = () => auth.RefreshAsync(new RefreshRequest(registered.RefreshToken), TestContext.Current.CancellationToken);

        var error = await reuse.Should().ThrowAsync<MedSyncException>();
        error.Which.Code.Should().Be("refresh_reuse");
    }

    [Fact]
    public async Task Failed_AI_call_keeps_outbox_message_for_retry()
    {
        var database = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(TestUser.System());
        services.AddDbContext<MedSyncDbContext>(options => options.UseInMemoryDatabase(database));
        services.AddScoped<IRiskScoringClient, FailingRiskClient>();
        await using var provider = services.BuildServiceProvider();
        await using (var seedScope = provider.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<MedSyncDbContext>();
            var request = new RiskScoreRequest("retry-test", "Invoice", Guid.NewGuid(), null, null, new Dictionary<string, object?>());
            db.OutboxMessages.Add(new OutboxMessage { Type = "RiskScoreRequested", PayloadJson = JsonSerializer.Serialize(request), CorrelationId = request.CorrelationId });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var worker = new OutboxRiskWorker(provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new RiskScoringOptions()), NullLogger<OutboxRiskWorker>.Instance);

        await worker.ProcessBatchAsync(TestContext.Current.CancellationToken);

        await using var verifyScope = provider.CreateAsyncScope();
        var message = await verifyScope.ServiceProvider.GetRequiredService<MedSyncDbContext>().OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        message.Status.Should().Be("Pending");
        message.AttemptCount.Should().Be(1);
        message.LastError.Should().Contain("unavailable");
    }

    [Fact]
    public async Task FastApi_client_accepts_documented_string_risk_band()
    {
        const string body = """
            {
              "scoreId": "score-1",
              "riskScore": 0.82,
              "riskBand": "High",
              "modelName": "test-model",
              "modelVersion": "1.0",
              "reasonCodes": ["TEST_REASON"],
              "explanation": "Test response",
              "expectedAmountMinor": 1000,
              "confidence": 0.77,
              "scoredAtUtc": "2026-08-15T10:42:11Z",
              "correlationId": "contract-test"
            }
            """;
        using var http = new HttpClient(new StaticJsonHandler(body)) { BaseAddress = new Uri("http://scorer.test") };
        var client = new HttpRiskScoringClient(http);
        var request = new RiskScoreRequest("contract-test", "Invoice", Guid.NewGuid(), null, null, new Dictionary<string, object?>());

        var response = await client.ScoreAsync(request, TestContext.Current.CancellationToken);

        response.RiskBand.Should().Be(RiskBand.High);
        response.ReasonCodes.Should().ContainSingle("TEST_REASON");
    }

    private static MedSyncDbContext Context(ICurrentUser user) => new(new DbContextOptionsBuilder<MedSyncDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, user);
    private static PriceBand Band(Guid item, string? state, FacilityLevel level, long reference) => new() { CatalogueItemId = item, StateCode = state, FacilityLevel = level, MinimumAmountMinor = reference - 10, ReferenceAmountMinor = reference, MaximumAmountMinor = reference + 10, EffectiveFromUtc = DateTimeOffset.UtcNow.AddDays(-1), Status = PriceBandStatus.Published };
    private static Invoice InvoiceFor(Guid hospital) => new() { PatientId = Guid.NewGuid(), EncounterId = Guid.NewGuid(), PrescriptionId = Guid.NewGuid(), CreatedByUserId = Guid.NewGuid(), OrganizationId = Guid.NewGuid(), HospitalId = hospital };
}

internal sealed record TestUser(Guid UserId, Guid? OrganizationId, Guid? HospitalId, IReadOnlySet<string> Roles) : ICurrentUser
{
    public string CorrelationId => "unit-test";
    public bool IsInRole(string role) => Roles.Contains(role);
    public static TestUser System() => new(Guid.Empty, null, null, new HashSet<string>());
}

internal sealed class FailingRiskClient : IRiskScoringClient
{
    public Task<RiskScoreResponse> ScoreAsync(RiskScoreRequest request, CancellationToken cancellationToken) => throw new HttpRequestException("AI service unavailable");
}

internal sealed class StaticJsonHandler(string body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });
}
