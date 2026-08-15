using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

namespace IntegrationTests;

public sealed class ApiJourneyTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Registration_refresh_rotation_and_above_ceiling_payment_control_work_end_to_end()
    {
        var dockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        var configuredDocker = !string.IsNullOrWhiteSpace(dockerHost);
        if (!configuredDocker && !File.Exists("/var/run/docker.sock") && !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".orbstack/run/docker.sock")))
        {
            Assert.Skip("Docker is required for PostgreSQL integration tests.");
            return;
        }
        await using var postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        try { await postgres.StartAsync(TestContext.Current.CancellationToken); }
        catch (Exception exception)
        {
            Assert.Skip($"Docker is required for PostgreSQL integration tests: {exception.Message}");
            return;
        }

        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MedSync"] = postgres.GetConnectionString(),
                ["Seed:Enabled"] = "true",
                ["Seed:Password"] = "MedSync-Dev-2026!",
                ["RiskScoring:Mode"] = "Simulator"
            }));
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var registration = await client.PostAsJsonAsync("/api/v1/auth/patients/register", new RegisterPatientRequest(
            $"patient-{Guid.NewGuid():N}@example.test", "Patient-Test-2026!", "Amina", "Yusuf", new DateOnly(1992, 5, 12), "Female", "+2348000000000"), Json, TestContext.Current.CancellationToken);
        registration.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await registration.Content.ReadFromJsonAsync<TokenResponse>(Json, TestContext.Current.CancellationToken);
        tokens.Should().NotBeNull();
        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(tokens!.RefreshToken), Json, TestContext.Current.CancellationToken);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var reused = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(tokens.RefreshToken), Json, TestContext.Current.CancellationToken);
        reused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var doctor = await Login(client, "doctor@medsync.local");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", doctor.AccessToken);
        var catalogue = await client.GetFromJsonAsync<PagedResult<CatalogueItem>>("/api/v1/catalogue/items", Json, TestContext.Current.CancellationToken);
        var item = catalogue!.Items.First();
        var patientResponse = await client.PostAsJsonAsync("/api/v1/patients", new CreatePatientRequest("David", "Okoro", new DateOnly(1985, 1, 1), "Male", null, null), Json, TestContext.Current.CancellationToken);
        var patient = await patientResponse.Content.ReadFromJsonAsync<Patient>(Json, TestContext.Current.CancellationToken);
        var encounterResponse = await client.PostAsJsonAsync("/api/v1/encounters", new CreateEncounterRequest(patient!.Id, "Fever", "Urgent"), Json, TestContext.Current.CancellationToken);
        var encounter = await encounterResponse.Content.ReadFromJsonAsync<Encounter>(Json, TestContext.Current.CancellationToken);
        var prescriptionResponse = await client.PostAsJsonAsync($"/api/v1/encounters/{encounter!.Id}/prescriptions", new CreatePrescriptionRequest([new PrescriptionItemRequest(item.Id, 1, "Once")]), Json, TestContext.Current.CancellationToken);
        var prescription = await prescriptionResponse.Content.ReadFromJsonAsync<Prescription>(Json, TestContext.Current.CancellationToken);

        var cashier = await Login(client, "cashier@medsync.local");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cashier.AccessToken);
        var priceResponse = await client.PostAsJsonAsync("/api/v1/pricing/resolve", new ResolvePriceRequest(item.Id, cashier.User.HospitalId!.Value, null, DateTimeOffset.UtcNow), Json, TestContext.Current.CancellationToken);
        var price = await priceResponse.Content.ReadFromJsonAsync<PriceResolution>(Json, TestContext.Current.CancellationToken);
        var invoiceResponse = await client.PostAsJsonAsync($"/api/v1/prescriptions/{prescription!.Id}/invoices", new CreateInvoiceRequest([new InvoiceItemPriceRequest(prescription.Lines[0].Id, price!.MaximumAmountMinor + 1, null)]), Json, TestContext.Current.CancellationToken);
        invoiceResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var invoice = await invoiceResponse.Content.ReadFromJsonAsync<Invoice>(Json, TestContext.Current.CancellationToken);
        invoice!.Status.Should().Be(InvoiceStatus.PriceReviewRequired);
        var payment = await client.PostAsJsonAsync($"/api/v1/invoices/{invoice.Id}/payments", new RecordPaymentRequest(PaymentMethod.Cash, invoice.TotalAmountMinor, "NGN", $"TEST-{Guid.NewGuid():N}"), Json, TestContext.Current.CancellationToken);
        payment.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    private static async Task<TokenResponse> Login(HttpClient client, string email)
    {
        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "MedSync-Dev-2026!"), Json, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(Json, TestContext.Current.CancellationToken))!;
    }
}
