using MedSync.Domain;

namespace MedSync.Application;

public sealed class MedSyncException(string message, int statusCode = 400, string code = "medsync_error") : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long Total);

public sealed record RegisterPatientRequest(string Email, string Password, string FirstName, string LastName, DateOnly DateOfBirth, string Sex, string? PhoneNumber);
public sealed record LoginRequest(string Email, string Password, Guid? OrganizationId = null);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAtUtc, UserProfile User);
public sealed record UserProfile(Guid Id, string Email, string DisplayName, Guid? OrganizationId, Guid? HospitalId, IReadOnlyList<string> Roles);

public sealed record CreateOrganizationRequest(string Name, string Code, OrganizationType Type, string? HospitalName, string? StateCode, FacilityLevel? FacilityLevel);
public sealed record InviteStaffRequest(string Email, string FirstName, string LastName, IReadOnlyList<string> Roles, string TemporaryPassword);
public sealed record CreateCatalogueItemRequest(string NationalCode, string Name, string Category, string Unit, string? GenericName, string? Strength, string? Form);
public sealed record CreatePriceBandRequest(Guid CatalogueItemId, string? StateCode, string? LocalGovernmentArea, FacilityLevel FacilityLevel, string? PayerType, long MinimumAmountMinor, long ReferenceAmountMinor, long MaximumAmountMinor, string Currency, DateTimeOffset EffectiveFromUtc, DateTimeOffset? EffectiveToUtc);
public sealed record ResolvePriceRequest(Guid CatalogueItemId, Guid HospitalId, string? PayerType, DateTimeOffset AtUtc);
public sealed record PriceResolution(Guid PriceBandId, int Version, long MinimumAmountMinor, long ReferenceAmountMinor, long MaximumAmountMinor, string Currency);

public sealed record CreatePatientRequest(string FirstName, string LastName, DateOnly DateOfBirth, string Sex, string? PhoneNumber, string? Email);
public sealed record CreateEncounterRequest(Guid PatientId, string Reason, string Priority);
public sealed record AddDiagnosisRequest(string Code, string Description, bool IsPrimary);
public sealed record CreateTestOrderRequest(string TestCode, string TestName, string? ClinicalNote);
public sealed record RecordTestResultRequest(string ResultText, string? StructuredJson, bool IsAbnormal);
public sealed record PrescriptionItemRequest(Guid CatalogueItemId, int Quantity, string Directions);
public sealed record CreatePrescriptionRequest(IReadOnlyList<PrescriptionItemRequest> Items);
public sealed record InvoiceItemPriceRequest(Guid PrescriptionLineId, long UnitAmountMinor, string? PayerType);
public sealed record CreateInvoiceRequest(IReadOnlyList<InvoiceItemPriceRequest> Items);
public sealed record CorrectInvoiceLinePriceRequest(long UnitAmountMinor);
public sealed record RecordPaymentRequest(PaymentMethod Method, long AmountMinor, string Currency, string ExternalReference);
public sealed record PriceExceptionRequestDto(string Reason);
public sealed record DecidePriceExceptionRequest(bool Approve, string DecisionNote);
public sealed record DispenseItemRequest(Guid InvoiceLineId, Guid InventoryBatchId, int QuantityDispensed);
public sealed record DispenseInvoiceRequest(IReadOnlyList<DispenseItemRequest> Items, bool Finalize);
public sealed record SettleRefundRequest(string SettlementReference);
public sealed record CreateComplaintRequest(Guid? HospitalId, Guid? InvoiceId, string Subject, string Description);
public sealed record ResolveReviewRequest(ReviewOutcome Outcome, string Note);
public sealed record GrantPatientAccessRequest(Guid ReviewerUserId, string Reason, int Hours = 24);

public sealed record RiskScoreRequest(string CorrelationId, string EntityType, Guid EntityId, Guid? OrganizationId, Guid? HospitalId, IReadOnlyDictionary<string, object?> Features);
public sealed record RiskScoreResponse(string ScoreId, double RiskScore, RiskBand RiskBand, string ModelName, string ModelVersion, IReadOnlyList<string> ReasonCodes, string? Explanation, long? ExpectedAmountMinor, double? Confidence, DateTimeOffset ScoredAtUtc, string CorrelationId);

public interface ICurrentUser
{
    Guid UserId { get; }
    Guid? OrganizationId { get; }
    Guid? HospitalId { get; }
    IReadOnlySet<string> Roles { get; }
    string CorrelationId { get; }
    bool IsInRole(string role);
}

public interface IAuthService
{
    Task<TokenResponse> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken cancellationToken);
    Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken);
    Task LogoutAsync(RefreshRequest request, CancellationToken cancellationToken);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken);
    Task<UserProfile> GetProfileAsync(CancellationToken cancellationToken);
}

public interface IMedSyncService
{
    Task<Organization> CreateOrganizationAsync(CreateOrganizationRequest request, CancellationToken ct);
    Task<UserProfile> InviteStaffAsync(Guid hospitalId, InviteStaffRequest request, CancellationToken ct);
    Task<CatalogueItem> CreateCatalogueItemAsync(CreateCatalogueItemRequest request, CancellationToken ct);
    Task<PagedResult<CatalogueItem>> GetCatalogueAsync(string? search, int page, int pageSize, CancellationToken ct);
    Task<PriceBand> CreatePriceBandAsync(CreatePriceBandRequest request, CancellationToken ct);
    Task<PriceBand> PublishPriceBandAsync(Guid id, CancellationToken ct);
    Task<PriceBand> ExpirePriceBandAsync(Guid id, CancellationToken ct);
    Task<PriceResolution> ResolvePriceAsync(ResolvePriceRequest request, CancellationToken ct);
    Task<Patient> CreatePatientAsync(CreatePatientRequest request, CancellationToken ct);
    Task<Encounter> CreateEncounterAsync(CreateEncounterRequest request, CancellationToken ct);
    Task<Diagnosis> AddDiagnosisAsync(Guid encounterId, AddDiagnosisRequest request, CancellationToken ct);
    Task<Encounter> CompleteEncounterAsync(Guid encounterId, CancellationToken ct);
    Task<TestOrder> CreateTestOrderAsync(Guid encounterId, CreateTestOrderRequest request, CancellationToken ct);
    Task<TestResult> RecordTestResultAsync(Guid testOrderId, RecordTestResultRequest request, CancellationToken ct);
    Task<Prescription> CreatePrescriptionAsync(Guid encounterId, CreatePrescriptionRequest request, CancellationToken ct);
    Task<Invoice> CreateInvoiceAsync(Guid prescriptionId, CreateInvoiceRequest request, CancellationToken ct);
    Task<Invoice> GetInvoiceAsync(Guid invoiceId, CancellationToken ct);
    Task<InvoiceLine> CorrectInvoiceLinePriceAsync(Guid invoiceLineId, CorrectInvoiceLinePriceRequest request, CancellationToken ct);
    Task<Payment> RecordPaymentAsync(Guid invoiceId, RecordPaymentRequest request, CancellationToken ct);
    Task<PriceExceptionRequest> RequestPriceExceptionAsync(Guid invoiceLineId, PriceExceptionRequestDto request, CancellationToken ct);
    Task<PriceExceptionRequest> DecidePriceExceptionAsync(Guid requestId, DecidePriceExceptionRequest request, CancellationToken ct);
    Task<PagedResult<Invoice>> GetDispensingQueueAsync(int page, int pageSize, CancellationToken ct);
    Task<PagedResult<InventoryBatch>> GetInventoryAsync(Guid? catalogueItemId, int page, int pageSize, CancellationToken ct);
    Task<Dispense> DispenseInvoiceAsync(Guid invoiceId, DispenseInvoiceRequest request, CancellationToken ct);
    Task<Refund> SettleRefundAsync(Guid refundId, SettleRefundRequest request, CancellationToken ct);
    Task<Complaint> CreateComplaintAsync(CreateComplaintRequest request, CancellationToken ct);
    Task<PagedResult<ReviewCase>> GetReviewsAsync(int page, int pageSize, CancellationToken ct);
    Task<ReviewCase> ResolveReviewAsync(Guid reviewId, ResolveReviewRequest request, CancellationToken ct);
    Task<GovernmentAccessGrant> GrantPatientAccessAsync(Guid reviewId, GrantPatientAccessRequest request, CancellationToken ct);
    Task<object> GetReviewEvidenceAsync(Guid reviewId, CancellationToken ct);
    Task<PagedResult<AuditEvent>> GetAuditEventsAsync(int page, int pageSize, CancellationToken ct);
    Task<object> GetPatientCareActivityAsync(CancellationToken ct);
    Task<PagedResult<Invoice>> GetMyInvoicesAsync(int page, int pageSize, CancellationToken ct);
    Task<PagedResult<Refund>> GetMyRefundsAsync(int page, int pageSize, CancellationToken ct);
}

public interface IRiskScoringClient
{
    Task<RiskScoreResponse> ScoreAsync(RiskScoreRequest request, CancellationToken cancellationToken);
}
