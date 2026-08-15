namespace MedSync.Domain;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

public abstract class HospitalEntity : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid HospitalId { get; set; }
}

public static class Roles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Cashier = "Cashier";
    public const string Pharmacy = "Pharmacy";
    public const string Laboratory = "Laboratory";
    public const string HospitalAdmin = "HospitalAdmin";
    public const string SystemAdmin = "SystemAdmin";
    public const string GovernmentReviewer = "GovernmentReviewer";
}

public enum OrganizationType { Hospital, GovernmentAgency, Insurer, Supplier }
public enum OrganizationStatus { Pending, Active, Suspended }
public enum FacilityLevel { Any, Primary, Secondary, Tertiary, RetailPharmacy }
public enum EncounterStatus { Created, InProgress, Completed, Cancelled }
public enum TestOrderStatus { Ordered, Resulted, Cancelled }
public enum PrescriptionStatus { Draft, Submitted, Cancelled }
public enum PriceBandStatus { Draft, Published, Expired }
public enum InvoiceStatus { Draft, PriceReviewRequired, AwaitingPayment, PartiallyPaid, Paid, Adjusted, Closed }
public enum PaymentMethod { Cash, Transfer, PosCard, InsurerAuthorization }
public enum DispenseStatus { Draft, Partial, Completed }
public enum RefundStatus { Pending, Settled, Cancelled }
public enum ComplaintStatus { Open, Investigating, Resolved, Rejected }
public enum ReviewStatus { New, Assigned, Investigating, Resolved }
public enum ReviewOutcome { None, Cleared, PolicyViolation, ConfirmedFraud, InsufficientEvidence }
public enum RiskBand { Low, Medium, High, Critical }

public sealed class Organization : Entity
{
    public required string Name { get; set; }
    public required string Code { get; set; }
    public OrganizationType Type { get; set; }
    public OrganizationStatus Status { get; set; } = OrganizationStatus.Active;
    public string CountryCode { get; set; } = "NG";
}

public sealed class Hospital : Entity
{
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Code { get; set; }
    public required string StateCode { get; set; }
    public string? LocalGovernmentArea { get; set; }
    public FacilityLevel Level { get; set; }
    public string TimeZoneId { get; set; } = "Africa/Lagos";
}

public sealed class UserMembership : Entity
{
    public Guid UserId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? HospitalId { get; set; }
    public required string RolesCsv { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class GovernmentAccessGrant : Entity
{
    public Guid ReviewerUserId { get; set; }
    public Guid ReviewCaseId { get; set; }
    public Guid PatientId { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public Guid ApprovedByUserId { get; set; }
}
