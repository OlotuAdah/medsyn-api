namespace MedSync.Domain;

public sealed class Patient : Entity
{
    public Guid? UserId { get; set; }
    public required string MedSyncNumber { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public required string Sex { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
}

public sealed class PatientHospitalRecord : HospitalEntity
{
    public Guid PatientId { get; set; }
    public required string MedicalRecordNumber { get; set; }
}

public sealed class Encounter : HospitalEntity
{
    public Guid PatientId { get; set; }
    public Guid DoctorUserId { get; set; }
    public required string Reason { get; set; }
    public string Priority { get; set; } = "Routine";
    public EncounterStatus Status { get; set; } = EncounterStatus.Created;
    public DateTimeOffset? CompletedAtUtc { get; set; }
}

public sealed class Diagnosis : HospitalEntity
{
    public Guid EncounterId { get; set; }
    public required string Code { get; set; }
    public required string Description { get; set; }
    public bool IsPrimary { get; set; }
    public Guid RecordedByUserId { get; set; }
}

public sealed class TestOrder : HospitalEntity
{
    public Guid EncounterId { get; set; }
    public required string TestCode { get; set; }
    public required string TestName { get; set; }
    public string? ClinicalNote { get; set; }
    public TestOrderStatus Status { get; set; } = TestOrderStatus.Ordered;
    public Guid OrderedByUserId { get; set; }
}

public sealed class TestResult : HospitalEntity
{
    public Guid TestOrderId { get; set; }
    public required string ResultText { get; set; }
    public string? StructuredJson { get; set; }
    public bool IsAbnormal { get; set; }
    public Guid RecordedByUserId { get; set; }
}

public sealed class Prescription : HospitalEntity
{
    public Guid EncounterId { get; set; }
    public Guid PrescribedByUserId { get; set; }
    public PrescriptionStatus Status { get; set; } = PrescriptionStatus.Draft;
    public DateTimeOffset? SubmittedAtUtc { get; set; }
    public List<PrescriptionLine> Lines { get; set; } = [];
}

public sealed class PrescriptionLine : HospitalEntity
{
    public Guid PrescriptionId { get; set; }
    public Guid CatalogueItemId { get; set; }
    public int Quantity { get; set; }
    public required string Directions { get; set; }
}
