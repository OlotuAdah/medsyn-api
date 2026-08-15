namespace MedSync.Domain;

public sealed class Complaint : Entity
{
    public Guid PatientId { get; set; }
    public Guid? HospitalId { get; set; }
    public Guid? InvoiceId { get; set; }
    public required string Subject { get; set; }
    public required string Description { get; set; }
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Open;
}

public sealed class RuleFinding : Entity
{
    public Guid? OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string RuleCode { get; set; }
    public required string Severity { get; set; }
    public required string Message { get; set; }
    public bool BlocksAction { get; set; }
}

public sealed class RiskAssessment : Entity
{
    public Guid? OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public double RiskScore { get; set; }
    public RiskBand RiskBand { get; set; }
    public required string ModelName { get; set; }
    public required string ModelVersion { get; set; }
    public required string ReasonCodesJson { get; set; }
    public string? Explanation { get; set; }
    public long? ExpectedAmountMinor { get; set; }
    public double? Confidence { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset ScoredAtUtc { get; set; }
}

public sealed class ReviewCase : Entity
{
    public Guid? OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public required string Reference { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public ReviewStatus Status { get; set; } = ReviewStatus.New;
    public ReviewOutcome Outcome { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public string? ResolutionNote { get; set; }
}

public sealed class AuditEvent : Entity
{
    public Guid? OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public Guid? UserId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public required string CorrelationId { get; set; }
    public string? MetadataJson { get; set; }
}

public sealed class OutboxMessage : Entity
{
    public required string Type { get; set; }
    public required string PayloadJson { get; set; }
    public required string CorrelationId { get; set; }
    public string Status { get; set; } = "Pending";
    public int AttemptCount { get; set; }
    public DateTimeOffset AvailableAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? LastError { get; set; }
}
