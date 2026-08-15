using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MedSync.Infrastructure;

public sealed class RiskScoringOptions
{
    public string Mode { get; set; } = "Simulator";
    public string BaseUrl { get; set; } = "http://localhost:8000";
    public double ReviewThreshold { get; set; } = 0.75;
}

public sealed class DeterministicRiskScoringClient : IRiskScoringClient
{
    public Task<RiskScoreResponse> ScoreAsync(RiskScoreRequest request, CancellationToken cancellationToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(request.CorrelationId + request.EntityId));
        var score = Math.Round(0.12 + BitConverter.ToUInt16(bytes, 0) / (double)ushort.MaxValue * 0.83, 4);
        var band = score switch { >= 0.9 => RiskBand.Critical, >= 0.75 => RiskBand.High, >= 0.45 => RiskBand.Medium, _ => RiskBand.Low };
        var reasons = score >= 0.75 ? new[] { "SIMULATED_RELATIONSHIP_ANOMALY", "HUMAN_REVIEW_REQUIRED" } : new[] { "SIMULATED_BASELINE" };
        return Task.FromResult(new RiskScoreResponse($"sim-{request.EntityId:N}", score, band, "medsync-deterministic-simulator", "1.0.0", reasons,
            "Development-only deterministic score. This is not a fraud verdict or a trained model output.", null, 1, DateTimeOffset.UtcNow, request.CorrelationId));
    }
}

public sealed class HttpRiskScoringClient(HttpClient httpClient) : IRiskScoringClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<RiskScoreResponse> ScoreAsync(RiskScoreRequest request, CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsJsonAsync("/v1/risk-scores", request, JsonOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RiskScoreResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Risk scoring service returned an empty response.");
    }
}

public sealed class OutboxRiskWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<RiskScoringOptions> options,
    ILogger<OutboxRiskWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try { await ProcessBatchAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Risk outbox processing failed; clinical operations remain unaffected."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedSyncDbContext>();
        var scorer = scope.ServiceProvider.GetRequiredService<IRiskScoringClient>();
        var now = DateTimeOffset.UtcNow;
        var messages = await db.OutboxMessages.Where(x => x.Type == "RiskScoreRequested" && x.Status == "Pending" && x.AvailableAtUtc <= now)
            .OrderBy(x => x.CreatedAtUtc).Take(20).ToListAsync(ct);
        foreach (var message in messages)
        {
            try
            {
                var request = JsonSerializer.Deserialize<RiskScoreRequest>(message.PayloadJson) ?? throw new InvalidOperationException("Invalid risk request payload.");
                if (await db.RiskAssessments.AnyAsync(x => x.CorrelationId == request.CorrelationId, ct))
                {
                    message.Status = "Processed";
                    message.ProcessedAtUtc = now;
                    continue;
                }
                var score = await scorer.ScoreAsync(request, ct);
                db.RiskAssessments.Add(new RiskAssessment
                {
                    OrganizationId = request.OrganizationId,
                    HospitalId = request.HospitalId,
                    EntityType = request.EntityType,
                    EntityId = request.EntityId,
                    RiskScore = score.RiskScore,
                    RiskBand = score.RiskBand,
                    ModelName = score.ModelName,
                    ModelVersion = score.ModelVersion,
                    ReasonCodesJson = JsonSerializer.Serialize(score.ReasonCodes),
                    Explanation = score.Explanation,
                    ExpectedAmountMinor = score.ExpectedAmountMinor,
                    Confidence = score.Confidence,
                    CorrelationId = score.CorrelationId,
                    ScoredAtUtc = score.ScoredAtUtc
                });
                if (score.RiskScore >= options.Value.ReviewThreshold && !await db.ReviewCases.AnyAsync(x => x.EntityType == request.EntityType && x.EntityId == request.EntityId && x.Status != ReviewStatus.Resolved, ct))
                {
                    db.ReviewCases.Add(new ReviewCase
                    {
                        OrganizationId = request.OrganizationId,
                        HospitalId = request.HospitalId,
                        Reference = $"ALT-{RandomNumberGenerator.GetInt32(100000, 999999)}",
                        EntityType = request.EntityType,
                        EntityId = request.EntityId,
                        Status = ReviewStatus.New
                    });
                }
                message.Status = "Processed";
                message.ProcessedAtUtc = now;
                message.LastError = null;
            }
            catch (Exception ex)
            {
                message.AttemptCount++;
                message.LastError = ex.Message[..Math.Min(1000, ex.Message.Length)];
                message.AvailableAtUtc = now.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(8, message.AttemptCount))));
                logger.LogWarning(ex, "Risk scoring failed for outbox message {OutboxMessageId}; retry {Attempt} scheduled.", message.Id, message.AttemptCount);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
