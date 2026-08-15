namespace MedSync.Domain;

public sealed class CatalogueItem : Entity
{
    public required string NationalCode { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? Form { get; set; }
    public required string Unit { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class PriceBand : Entity
{
    public Guid CatalogueItemId { get; set; }
    public string? StateCode { get; set; }
    public string? LocalGovernmentArea { get; set; }
    public FacilityLevel FacilityLevel { get; set; }
    public string? PayerType { get; set; }
    public long MinimumAmountMinor { get; set; }
    public long ReferenceAmountMinor { get; set; }
    public long MaximumAmountMinor { get; set; }
    public string Currency { get; set; } = "NGN";
    public DateTimeOffset EffectiveFromUtc { get; set; }
    public DateTimeOffset? EffectiveToUtc { get; set; }
    public int Version { get; set; } = 1;
    public PriceBandStatus Status { get; set; } = PriceBandStatus.Draft;
    public Guid CreatedByUserId { get; set; }
    public Guid? PublishedByUserId { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }
}

public sealed class Invoice : HospitalEntity
{
    public Guid PatientId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid PrescriptionId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public string Currency { get; set; } = "NGN";
    public long TotalAmountMinor { get; set; }
    public long PaidAmountMinor { get; set; }
    public List<InvoiceLine> Lines { get; set; } = [];
}

public sealed class InvoiceLine : HospitalEntity
{
    public Guid InvoiceId { get; set; }
    public Guid PrescriptionLineId { get; set; }
    public Guid CatalogueItemId { get; set; }
    public int Quantity { get; set; }
    public long UnitAmountMinor { get; set; }
    public long LineTotalAmountMinor { get; set; }
    public Guid PriceBandId { get; set; }
    public int PriceBandVersion { get; set; }
    public long ApprovedMinimumMinor { get; set; }
    public long ApprovedReferenceMinor { get; set; }
    public long ApprovedMaximumMinor { get; set; }
    public bool HasApprovedException { get; set; }
}

public sealed class PriceExceptionRequest : HospitalEntity
{
    public Guid InvoiceLineId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public required string Reason { get; set; }
    public string Status { get; set; } = "Pending";
    public Guid? DecidedByUserId { get; set; }
    public DateTimeOffset? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }
}

public sealed class Payment : HospitalEntity
{
    public Guid InvoiceId { get; set; }
    public Guid RecordedByUserId { get; set; }
    public PaymentMethod Method { get; set; }
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = "NGN";
    public required string ExternalReference { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
}

public sealed class PaymentAllocation : HospitalEntity
{
    public Guid PaymentId { get; set; }
    public Guid InvoiceId { get; set; }
    public long AmountMinor { get; set; }
}

public sealed class InventoryBatch : HospitalEntity
{
    public Guid CatalogueItemId { get; set; }
    public required string BatchNumber { get; set; }
    public DateOnly ExpiryDate { get; set; }
    public int QuantityOnHand { get; set; }
    public uint Version { get; set; }
}

public sealed class StockTransaction : HospitalEntity
{
    public Guid InventoryBatchId { get; set; }
    public Guid CatalogueItemId { get; set; }
    public int QuantityDelta { get; set; }
    public required string Reason { get; set; }
    public Guid ReferenceId { get; set; }
    public Guid PerformedByUserId { get; set; }
}

public sealed class Dispense : HospitalEntity
{
    public Guid InvoiceId { get; set; }
    public Guid DispensedByUserId { get; set; }
    public DispenseStatus Status { get; set; }
    public DateTimeOffset? FinalizedAtUtc { get; set; }
    public List<DispenseLine> Lines { get; set; } = [];
}

public sealed class DispenseLine : HospitalEntity
{
    public Guid DispenseId { get; set; }
    public Guid InvoiceLineId { get; set; }
    public Guid InventoryBatchId { get; set; }
    public int QuantityDispensed { get; set; }
}

public sealed class CreditNote : HospitalEntity
{
    public Guid InvoiceId { get; set; }
    public required string Number { get; set; }
    public long AmountMinor { get; set; }
    public required string Reason { get; set; }
}

public sealed class Refund : HospitalEntity
{
    public Guid PatientId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid CreditNoteId { get; set; }
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = "NGN";
    public RefundStatus Status { get; set; } = RefundStatus.Pending;
    public Guid? SettledByUserId { get; set; }
    public DateTimeOffset? SettledAtUtc { get; set; }
    public string? SettlementReference { get; set; }
}
