using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Diagnostics.CodeAnalysis;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedSync.Infrastructure;

public sealed class MedSyncService(MedSyncDbContext db, ICurrentUser currentUser, UserManager<ApplicationUser> userManager) : IMedSyncService
{
    public async Task<Organization> CreateOrganizationAsync(CreateOrganizationRequest request, CancellationToken ct)
    {
        Require(Roles.SystemAdmin);
        if (await db.Organizations.AnyAsync(x => x.Code == request.Code, ct)) Conflict("Organization code already exists.");
        var organization = new Organization { Name = request.Name.Trim(), Code = request.Code.Trim().ToUpperInvariant(), Type = request.Type };
        db.Organizations.Add(organization);
        if (request.Type == OrganizationType.Hospital)
        {
            if (string.IsNullOrWhiteSpace(request.HospitalName) || string.IsNullOrWhiteSpace(request.StateCode) || request.FacilityLevel is null)
                BadRequest("Hospital name, state and facility level are required.");
            db.Hospitals.Add(new Hospital
            {
                OrganizationId = organization.Id,
                Name = request.HospitalName!.Trim(),
                Code = request.Code.Trim().ToUpperInvariant(),
                StateCode = request.StateCode!.Trim().ToUpperInvariant(),
                Level = request.FacilityLevel!.Value
            });
        }
        Audit("Organization.Created", organization);
        await db.SaveChangesAsync(ct);
        return organization;
    }

    public async Task<UserProfile> InviteStaffAsync(Guid hospitalId, InviteStaffRequest request, CancellationToken ct)
    {
        RequireAny(Roles.HospitalAdmin, Roles.SystemAdmin);
        var hospital = await db.Hospitals.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == hospitalId, ct) ?? NotFound<Hospital>();
        if (!currentUser.IsInRole(Roles.SystemAdmin) && currentUser.HospitalId != hospitalId) Forbidden();
        var allowed = new[] { Roles.Doctor, Roles.Cashier, Roles.Pharmacy, Roles.Laboratory, Roles.HospitalAdmin };
        if (request.Roles.Count == 0 || request.Roles.Any(x => !allowed.Contains(x))) BadRequest("One or more staff roles are invalid.");
        var email = request.Email.Trim().ToLowerInvariant();
        if (await userManager.FindByEmailAsync(email) is not null) Conflict("A user with this email already exists.");
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim() };
        var create = await userManager.CreateAsync(user, request.TemporaryPassword);
        if (!create.Succeeded) BadRequest(string.Join("; ", create.Errors.Select(x => x.Description)));
        db.UserMemberships.Add(new UserMembership { UserId = user.Id, OrganizationId = hospital.OrganizationId, HospitalId = hospital.Id, RolesCsv = string.Join(',', request.Roles.Distinct()) });
        Audit("Staff.Invited", user.Id, nameof(ApplicationUser), hospital.OrganizationId, hospital.Id);
        await db.SaveChangesAsync(ct);
        return new UserProfile(user.Id, email, $"{user.FirstName} {user.LastName}", hospital.OrganizationId, hospital.Id, request.Roles);
    }

    public async Task<CatalogueItem> CreateCatalogueItemAsync(CreateCatalogueItemRequest request, CancellationToken ct)
    {
        RequireAny(Roles.GovernmentReviewer, Roles.SystemAdmin);
        if (await db.CatalogueItems.AnyAsync(x => x.NationalCode == request.NationalCode, ct)) Conflict("National catalogue code already exists.");
        var item = new CatalogueItem
        {
            NationalCode = request.NationalCode.Trim().ToUpperInvariant(),
            Name = request.Name.Trim(),
            Category = request.Category.Trim(),
            Unit = request.Unit.Trim(),
            GenericName = request.GenericName?.Trim(),
            Strength = request.Strength?.Trim(),
            Form = request.Form?.Trim()
        };
        db.CatalogueItems.Add(item);
        Audit("CatalogueItem.Created", item);
        await db.SaveChangesAsync(ct);
        return item;
    }

    public async Task<PagedResult<CatalogueItem>> GetCatalogueAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Page(page, pageSize);
        var query = db.CatalogueItems.AsNoTracking().Where(x => x.IsActive);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Name.Contains(search) || x.NationalCode.Contains(search));
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderBy(x => x.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<PriceBand> CreatePriceBandAsync(CreatePriceBandRequest request, CancellationToken ct)
    {
        Require(Roles.GovernmentReviewer);
        ValidateMoney(request.MinimumAmountMinor, request.ReferenceAmountMinor, request.MaximumAmountMinor);
        if (request.EffectiveToUtc.HasValue && request.EffectiveToUtc <= request.EffectiveFromUtc) BadRequest("Effective end must be after effective start.");
        if (!await db.CatalogueItems.AnyAsync(x => x.Id == request.CatalogueItemId && x.IsActive, ct)) NotFound<CatalogueItem>();
        var version = (await db.PriceBands.Where(x => x.CatalogueItemId == request.CatalogueItemId).MaxAsync(x => (int?)x.Version, ct) ?? 0) + 1;
        var band = new PriceBand
        {
            CatalogueItemId = request.CatalogueItemId,
            StateCode = EmptyToNull(request.StateCode)?.ToUpperInvariant(),
            LocalGovernmentArea = EmptyToNull(request.LocalGovernmentArea),
            FacilityLevel = request.FacilityLevel,
            PayerType = EmptyToNull(request.PayerType),
            MinimumAmountMinor = request.MinimumAmountMinor,
            ReferenceAmountMinor = request.ReferenceAmountMinor,
            MaximumAmountMinor = request.MaximumAmountMinor,
            Currency = request.Currency.ToUpperInvariant(),
            EffectiveFromUtc = request.EffectiveFromUtc.ToUniversalTime(),
            EffectiveToUtc = request.EffectiveToUtc?.ToUniversalTime(),
            Version = version,
            CreatedByUserId = currentUser.UserId
        };
        db.PriceBands.Add(band);
        Audit("PriceBand.Drafted", band);
        await db.SaveChangesAsync(ct);
        return band;
    }

    public async Task<PriceBand> PublishPriceBandAsync(Guid id, CancellationToken ct)
    {
        Require(Roles.GovernmentReviewer);
        var band = await db.PriceBands.SingleOrDefaultAsync(x => x.Id == id, ct) ?? NotFound<PriceBand>();
        if (band.Status != PriceBandStatus.Draft) Conflict("Only draft price bands can be published.");
        var conflicts = await db.PriceBands.AnyAsync(x => x.Id != id && x.CatalogueItemId == band.CatalogueItemId && x.Status == PriceBandStatus.Published
            && x.StateCode == band.StateCode && x.LocalGovernmentArea == band.LocalGovernmentArea && x.FacilityLevel == band.FacilityLevel && x.PayerType == band.PayerType
            && (x.EffectiveToUtc == null || x.EffectiveToUtc > band.EffectiveFromUtc) && (band.EffectiveToUtc == null || x.EffectiveFromUtc < band.EffectiveToUtc), ct);
        if (conflicts) Conflict("An equally specific published price band overlaps this effective period.");
        band.Status = PriceBandStatus.Published;
        band.PublishedByUserId = currentUser.UserId;
        band.PublishedAtUtc = DateTimeOffset.UtcNow;
        Audit("PriceBand.Published", band);
        await db.SaveChangesAsync(ct);
        return band;
    }

    public async Task<PriceBand> ExpirePriceBandAsync(Guid id, CancellationToken ct)
    {
        Require(Roles.GovernmentReviewer);
        var band = await db.PriceBands.SingleOrDefaultAsync(x => x.Id == id, ct) ?? NotFound<PriceBand>();
        if (band.Status != PriceBandStatus.Published) Conflict("Only published price bands can be expired.");
        band.Status = PriceBandStatus.Expired;
        band.EffectiveToUtc ??= DateTimeOffset.UtcNow;
        Audit("PriceBand.Expired", band);
        await db.SaveChangesAsync(ct);
        return band;
    }

    public async Task<PriceResolution> ResolvePriceAsync(ResolvePriceRequest request, CancellationToken ct)
    {
        var hospital = await db.Hospitals.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.HospitalId, ct) ?? NotFound<Hospital>();
        var at = request.AtUtc.ToUniversalTime();
        var payer = EmptyToNull(request.PayerType);
        var band = await db.PriceBands.AsNoTracking()
            .Where(x => x.CatalogueItemId == request.CatalogueItemId && x.Status == PriceBandStatus.Published && x.EffectiveFromUtc <= at && (x.EffectiveToUtc == null || x.EffectiveToUtc > at)
                && (x.StateCode == null || x.StateCode == hospital.StateCode) && (x.LocalGovernmentArea == null || x.LocalGovernmentArea == hospital.LocalGovernmentArea)
                && (x.FacilityLevel == FacilityLevel.Any || x.FacilityLevel == hospital.Level) && (x.PayerType == null || x.PayerType == payer))
            .OrderByDescending(x => (x.LocalGovernmentArea != null ? 8 : 0) + (x.StateCode != null ? 4 : 0) + (x.FacilityLevel != FacilityLevel.Any ? 2 : 0) + (x.PayerType != null ? 1 : 0))
            .ThenByDescending(x => x.EffectiveFromUtc).ThenByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        if (band is null) throw new MedSyncException("No approved price band applies to this item and hospital.", 422, "price_band_missing");
        return new PriceResolution(band.Id, band.Version, band.MinimumAmountMinor, band.ReferenceAmountMinor, band.MaximumAmountMinor, band.Currency);
    }

    public async Task<Patient> CreatePatientAsync(CreatePatientRequest request, CancellationToken ct)
    {
        RequireHospitalRole(Roles.Doctor, Roles.HospitalAdmin);
        var patient = new Patient
        {
            MedSyncNumber = $"MS-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            DateOfBirth = request.DateOfBirth,
            Sex = request.Sex,
            PhoneNumber = request.PhoneNumber,
            Email = request.Email
        };
        db.Patients.Add(patient);
        db.PatientHospitalRecords.Add(new PatientHospitalRecord
        {
            PatientId = patient.Id,
            OrganizationId = OrgId(),
            HospitalId = HospitalId(),
            MedicalRecordNumber = $"MRN-{DateTimeOffset.UtcNow:yyyy}-{RandomNumberGenerator.GetInt32(10000, 99999)}"
        });
        Audit("Patient.Created", patient);
        await db.SaveChangesAsync(ct);
        return patient;
    }

    public async Task<Encounter> CreateEncounterAsync(CreateEncounterRequest request, CancellationToken ct)
    {
        Require(Roles.Doctor);
        var hospitalId = HospitalId();
        if (!await db.PatientHospitalRecords.AnyAsync(x => x.PatientId == request.PatientId && x.HospitalId == hospitalId, ct))
            throw new MedSyncException("Patient is not registered at this hospital.", 404, "patient_not_registered");
        var encounter = new Encounter { PatientId = request.PatientId, DoctorUserId = currentUser.UserId, Reason = request.Reason.Trim(), Priority = request.Priority, Status = EncounterStatus.InProgress, OrganizationId = OrgId(), HospitalId = hospitalId };
        db.Encounters.Add(encounter);
        Audit("Encounter.Created", encounter);
        await db.SaveChangesAsync(ct);
        return encounter;
    }

    public async Task<Diagnosis> AddDiagnosisAsync(Guid encounterId, AddDiagnosisRequest request, CancellationToken ct)
    {
        Require(Roles.Doctor);
        var encounter = await OwnedEncounter(encounterId, ct);
        if (encounter.DoctorUserId != currentUser.UserId) Forbidden("Only the attending doctor can record a diagnosis.");
        var diagnosis = new Diagnosis { EncounterId = encounterId, Code = request.Code.Trim(), Description = request.Description.Trim(), IsPrimary = request.IsPrimary, RecordedByUserId = currentUser.UserId, OrganizationId = OrgId(), HospitalId = HospitalId() };
        db.Diagnoses.Add(diagnosis);
        Audit("Diagnosis.Recorded", diagnosis);
        await db.SaveChangesAsync(ct);
        return diagnosis;
    }

    public async Task<Encounter> CompleteEncounterAsync(Guid encounterId, CancellationToken ct)
    {
        Require(Roles.Doctor);
        var encounter = await OwnedEncounter(encounterId, ct);
        if (encounter.DoctorUserId != currentUser.UserId) Forbidden("Only the attending doctor can complete this encounter.");
        if (!await db.Diagnoses.AnyAsync(x => x.EncounterId == encounterId, ct)) BadRequest("At least one diagnosis is required before completion.");
        encounter.Status = EncounterStatus.Completed;
        encounter.CompletedAtUtc = DateTimeOffset.UtcNow;
        Audit("Encounter.Completed", encounter);
        await db.SaveChangesAsync(ct);
        return encounter;
    }

    public async Task<TestOrder> CreateTestOrderAsync(Guid encounterId, CreateTestOrderRequest request, CancellationToken ct)
    {
        Require(Roles.Doctor);
        var encounter = await OwnedEncounter(encounterId, ct);
        if (encounter.DoctorUserId != currentUser.UserId) Forbidden("Only the attending doctor can order tests.");
        var order = new TestOrder { EncounterId = encounterId, TestCode = request.TestCode.Trim(), TestName = request.TestName.Trim(), ClinicalNote = request.ClinicalNote, OrderedByUserId = currentUser.UserId, OrganizationId = OrgId(), HospitalId = HospitalId() };
        db.TestOrders.Add(order);
        Audit("TestOrder.Created", order);
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<TestResult> RecordTestResultAsync(Guid testOrderId, RecordTestResultRequest request, CancellationToken ct)
    {
        RequireAny(Roles.Laboratory, Roles.Doctor);
        var order = await db.TestOrders.SingleOrDefaultAsync(x => x.Id == testOrderId, ct) ?? NotFound<TestOrder>();
        if (order.Status != TestOrderStatus.Ordered) Conflict("This test order cannot accept another result.");
        var result = new TestResult { TestOrderId = testOrderId, ResultText = request.ResultText, StructuredJson = request.StructuredJson, IsAbnormal = request.IsAbnormal, RecordedByUserId = currentUser.UserId, OrganizationId = OrgId(), HospitalId = HospitalId() };
        order.Status = TestOrderStatus.Resulted;
        db.TestResults.Add(result);
        Audit("TestResult.Recorded", result);
        await db.SaveChangesAsync(ct);
        return result;
    }

    public async Task<Prescription> CreatePrescriptionAsync(Guid encounterId, CreatePrescriptionRequest request, CancellationToken ct)
    {
        Require(Roles.Doctor);
        var encounter = await OwnedEncounter(encounterId, ct);
        if (encounter.DoctorUserId != currentUser.UserId) Forbidden("Only the attending doctor can prescribe for this encounter.");
        if (request.Items.Count == 0 || request.Items.Any(x => x.Quantity <= 0) || request.Items.Select(x => x.CatalogueItemId).Distinct().Count() != request.Items.Count)
            BadRequest("Prescription items must be unique and have a positive quantity.");
        var validIds = await db.CatalogueItems.Where(x => request.Items.Select(i => i.CatalogueItemId).Contains(x.Id) && x.IsActive).Select(x => x.Id).ToListAsync(ct);
        if (validIds.Count != request.Items.Count) BadRequest("One or more catalogue items are invalid.");
        var prescription = new Prescription { EncounterId = encounterId, PrescribedByUserId = currentUser.UserId, Status = PrescriptionStatus.Submitted, SubmittedAtUtc = DateTimeOffset.UtcNow, OrganizationId = OrgId(), HospitalId = HospitalId() };
        prescription.Lines = request.Items.Select(x => new PrescriptionLine { PrescriptionId = prescription.Id, CatalogueItemId = x.CatalogueItemId, Quantity = x.Quantity, Directions = x.Directions.Trim(), OrganizationId = OrgId(), HospitalId = HospitalId() }).ToList();
        db.Prescriptions.Add(prescription);
        EnqueueRisk("Prescription", prescription.Id, new { encounter.PatientId, encounterId, Items = request.Items.Count });
        Audit("Prescription.Submitted", prescription);
        await db.SaveChangesAsync(ct);
        return prescription;
    }

    public async Task<Invoice> CreateInvoiceAsync(Guid prescriptionId, CreateInvoiceRequest request, CancellationToken ct)
    {
        Require(Roles.Cashier);
        var prescription = await db.Prescriptions.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == prescriptionId, ct) ?? NotFound<Prescription>();
        if (prescription.Status != PrescriptionStatus.Submitted) Conflict("Only submitted prescriptions can be invoiced.");
        var encounter = await db.Encounters.SingleAsync(x => x.Id == prescription.EncounterId, ct);
        if (encounter.DoctorUserId == currentUser.UserId) Forbidden("The prescriber cannot invoice the same encounter.");
        if (await db.Invoices.AnyAsync(x => x.PrescriptionId == prescriptionId && x.Status != InvoiceStatus.Closed, ct)) Conflict("This prescription already has an active invoice.");
        if (request.Items.Count != prescription.Lines.Count || request.Items.Select(x => x.PrescriptionLineId).Distinct().Count() != request.Items.Count)
            BadRequest("Every prescription line must appear exactly once on the invoice.");

        var invoice = new Invoice
        {
            PatientId = encounter.PatientId,
            EncounterId = encounter.Id,
            PrescriptionId = prescription.Id,
            CreatedByUserId = currentUser.UserId,
            OrganizationId = OrgId(),
            HospitalId = HospitalId(),
            Status = InvoiceStatus.AwaitingPayment
        };
        foreach (var price in request.Items)
        {
            var line = prescription.Lines.SingleOrDefault(x => x.Id == price.PrescriptionLineId) ?? throw new MedSyncException("Invoice contains a line that was not prescribed.", 422, "prescription_mismatch");
            if (price.UnitAmountMinor <= 0) BadRequest("Unit prices must be positive.");
            var resolution = await ResolvePriceAsync(new ResolvePriceRequest(line.CatalogueItemId, HospitalId(), price.PayerType, DateTimeOffset.UtcNow), ct);
            var invoiceLine = new InvoiceLine
            {
                InvoiceId = invoice.Id,
                PrescriptionLineId = line.Id,
                CatalogueItemId = line.CatalogueItemId,
                Quantity = line.Quantity,
                UnitAmountMinor = price.UnitAmountMinor,
                LineTotalAmountMinor = checked(price.UnitAmountMinor * line.Quantity),
                PriceBandId = resolution.PriceBandId,
                PriceBandVersion = resolution.Version,
                ApprovedMinimumMinor = resolution.MinimumAmountMinor,
                ApprovedReferenceMinor = resolution.ReferenceAmountMinor,
                ApprovedMaximumMinor = resolution.MaximumAmountMinor,
                OrganizationId = OrgId(),
                HospitalId = HospitalId()
            };
            invoice.Lines.Add(invoiceLine);
            invoice.TotalAmountMinor = checked(invoice.TotalAmountMinor + invoiceLine.LineTotalAmountMinor);
            if (price.UnitAmountMinor > resolution.MaximumAmountMinor)
            {
                invoice.Status = InvoiceStatus.PriceReviewRequired;
                db.RuleFindings.Add(new RuleFinding { OrganizationId = OrgId(), HospitalId = HospitalId(), EntityType = nameof(InvoiceLine), EntityId = invoiceLine.Id, RuleCode = "PRICE_ABOVE_APPROVED_MAX", Severity = "High", Message = "The entered unit price exceeds the applicable government maximum.", BlocksAction = true });
            }
            else if (price.UnitAmountMinor < resolution.MinimumAmountMinor)
            {
                db.RuleFindings.Add(new RuleFinding { OrganizationId = OrgId(), HospitalId = HospitalId(), EntityType = nameof(InvoiceLine), EntityId = invoiceLine.Id, RuleCode = "PRICE_BELOW_APPROVED_MIN", Severity = "Medium", Message = "The entered unit price is below the approved range and should be reviewed.", BlocksAction = false });
            }
        }
        db.Invoices.Add(invoice);
        EnqueueRisk("Invoice", invoice.Id, new { invoice.PatientId, invoice.EncounterId, invoice.TotalAmountMinor, LineCount = invoice.Lines.Count, CashierUserId = currentUser.UserId, PrescriberUserId = encounter.DoctorUserId });
        Audit("Invoice.Created", invoice);
        await db.SaveChangesAsync(ct);
        return invoice;
    }

    public async Task<Invoice> GetInvoiceAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? NotFound<Invoice>();
        if (currentUser.IsInRole(Roles.Patient))
        {
            var patientId = await CurrentPatientId(ct);
            if (invoice.PatientId != patientId) Forbidden();
        }
        return invoice;
    }

    public async Task<InvoiceLine> CorrectInvoiceLinePriceAsync(Guid invoiceLineId, CorrectInvoiceLinePriceRequest request, CancellationToken ct)
    {
        Require(Roles.Cashier);
        if (request.UnitAmountMinor <= 0) BadRequest("Unit price must be positive.");
        var line = await db.InvoiceLines.SingleOrDefaultAsync(x => x.Id == invoiceLineId, ct) ?? NotFound<InvoiceLine>();
        var invoice = await db.Invoices.Include(x => x.Lines).SingleAsync(x => x.Id == line.InvoiceId, ct);
        if (invoice.PaidAmountMinor > 0) Conflict("Prices cannot be changed after payment has started.");
        if (request.UnitAmountMinor > line.ApprovedMaximumMinor) BadRequest("Corrected price still exceeds the government maximum.");
        line.UnitAmountMinor = request.UnitAmountMinor;
        line.LineTotalAmountMinor = checked(request.UnitAmountMinor * line.Quantity);
        line.HasApprovedException = false;
        invoice.TotalAmountMinor = invoice.Lines.Sum(x => x.LineTotalAmountMinor);
        invoice.Status = invoice.Lines.Any(x => x.UnitAmountMinor > x.ApprovedMaximumMinor && !x.HasApprovedException) ? InvoiceStatus.PriceReviewRequired : InvoiceStatus.AwaitingPayment;
        Audit("InvoiceLine.PriceCorrected", line);
        await db.SaveChangesAsync(ct);
        return line;
    }

    public async Task<Payment> RecordPaymentAsync(Guid invoiceId, RecordPaymentRequest request, CancellationToken ct)
    {
        Require(Roles.Cashier);
        if (request.AmountMinor <= 0) BadRequest("Payment amount must be positive.");
        var invoice = await db.Invoices.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? NotFound<Invoice>();
        var encounter = await db.Encounters.SingleAsync(x => x.Id == invoice.EncounterId, ct);
        if (encounter.DoctorUserId == currentUser.UserId) Forbidden("The prescriber cannot collect payment for the same encounter.");
        if (invoice.Status == InvoiceStatus.PriceReviewRequired || invoice.Lines.Any(x => x.UnitAmountMinor > x.ApprovedMaximumMinor && !x.HasApprovedException))
            throw new MedSyncException("Payment is blocked until every above-ceiling price is corrected or approved by government.", 422, "price_review_required");
        if (invoice.Status is InvoiceStatus.Paid or InvoiceStatus.Closed) Conflict("This invoice is already fully paid or closed.");
        if (!string.Equals(invoice.Currency, request.Currency, StringComparison.OrdinalIgnoreCase)) BadRequest("Payment currency does not match the invoice.");
        var outstanding = invoice.TotalAmountMinor - invoice.PaidAmountMinor;
        if (request.AmountMinor > outstanding) BadRequest("Payment exceeds the outstanding invoice balance.");
        var payment = new Payment
        {
            InvoiceId = invoice.Id,
            RecordedByUserId = currentUser.UserId,
            Method = request.Method,
            AmountMinor = request.AmountMinor,
            Currency = invoice.Currency,
            ExternalReference = request.ExternalReference.Trim(),
            ReceiptNumber = $"RCT-{DateTimeOffset.UtcNow:yyyyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            OrganizationId = OrgId(),
            HospitalId = HospitalId()
        };
        db.Payments.Add(payment);
        db.PaymentAllocations.Add(new PaymentAllocation { PaymentId = payment.Id, InvoiceId = invoice.Id, AmountMinor = payment.AmountMinor, OrganizationId = OrgId(), HospitalId = HospitalId() });
        invoice.PaidAmountMinor += payment.AmountMinor;
        invoice.Status = invoice.PaidAmountMinor == invoice.TotalAmountMinor ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        EnqueueRisk("Payment", payment.Id, new { invoice.PatientId, InvoiceId = invoice.Id, payment.AmountMinor, payment.Method, CashierUserId = currentUser.UserId });
        Audit("Payment.Recorded", payment);
        await db.SaveChangesAsync(ct);
        return payment;
    }

    public async Task<PriceExceptionRequest> RequestPriceExceptionAsync(Guid invoiceLineId, PriceExceptionRequestDto request, CancellationToken ct)
    {
        Require(Roles.Cashier);
        var line = await db.InvoiceLines.SingleOrDefaultAsync(x => x.Id == invoiceLineId, ct) ?? NotFound<InvoiceLine>();
        if (line.UnitAmountMinor <= line.ApprovedMaximumMinor) BadRequest("This invoice line does not exceed the approved maximum.");
        if (await db.PriceExceptionRequests.AnyAsync(x => x.InvoiceLineId == invoiceLineId && x.Status == "Pending", ct)) Conflict("A price exception is already pending.");
        var exception = new PriceExceptionRequest { InvoiceLineId = invoiceLineId, RequestedByUserId = currentUser.UserId, Reason = request.Reason.Trim(), OrganizationId = OrgId(), HospitalId = HospitalId() };
        db.PriceExceptionRequests.Add(exception);
        Audit("PriceException.Requested", exception);
        await db.SaveChangesAsync(ct);
        return exception;
    }

    public async Task<PriceExceptionRequest> DecidePriceExceptionAsync(Guid requestId, DecidePriceExceptionRequest request, CancellationToken ct)
    {
        Require(Roles.GovernmentReviewer);
        var exception = await db.PriceExceptionRequests.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == requestId, ct) ?? NotFound<PriceExceptionRequest>();
        if (exception.Status != "Pending") Conflict("This exception request has already been decided.");
        var line = await db.InvoiceLines.IgnoreQueryFilters().SingleAsync(x => x.Id == exception.InvoiceLineId, ct);
        exception.Status = request.Approve ? "Approved" : "Rejected";
        exception.DecidedByUserId = currentUser.UserId;
        exception.DecidedAtUtc = DateTimeOffset.UtcNow;
        exception.DecisionNote = request.DecisionNote;
        line.HasApprovedException = request.Approve;
        var invoice = await db.Invoices.IgnoreQueryFilters().Include(x => x.Lines).SingleAsync(x => x.Id == line.InvoiceId, ct);
        if (request.Approve && invoice.Lines.All(x => x.UnitAmountMinor <= x.ApprovedMaximumMinor || x.HasApprovedException)) invoice.Status = InvoiceStatus.AwaitingPayment;
        Audit(request.Approve ? "PriceException.Approved" : "PriceException.Rejected", exception.Id, nameof(PriceExceptionRequest), exception.OrganizationId, exception.HospitalId);
        await db.SaveChangesAsync(ct);
        return exception;
    }

    public async Task<PagedResult<Invoice>> GetDispensingQueueAsync(int page, int pageSize, CancellationToken ct)
    {
        Require(Roles.Pharmacy);
        (page, pageSize) = Page(page, pageSize);
        var query = db.Invoices.AsNoTracking().Include(x => x.Lines).Where(x => x.Status == InvoiceStatus.Paid || x.Status == InvoiceStatus.Adjusted);
        var completed = db.Dispenses.Where(x => x.Status == DispenseStatus.Completed).Select(x => x.InvoiceId);
        query = query.Where(x => !completed.Contains(x.Id));
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderBy(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<PagedResult<InventoryBatch>> GetInventoryAsync(Guid? catalogueItemId, int page, int pageSize, CancellationToken ct)
    {
        Require(Roles.Pharmacy);
        (page, pageSize) = Page(page, pageSize);
        var query = db.InventoryBatches.AsNoTracking();
        if (catalogueItemId.HasValue) query = query.Where(x => x.CatalogueItemId == catalogueItemId);
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderBy(x => x.ExpiryDate).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<Dispense> DispenseInvoiceAsync(Guid invoiceId, DispenseInvoiceRequest request, CancellationToken ct)
    {
        Require(Roles.Pharmacy);
        if (request.Items.Count == 0 || request.Items.Any(x => x.QuantityDispensed <= 0) || request.Items.Select(x => x.InvoiceLineId).Distinct().Count() != request.Items.Count)
            BadRequest("Dispensing lines must be unique and have a positive quantity.");
        var invoice = await db.Invoices.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == invoiceId, ct) ?? NotFound<Invoice>();
        if (invoice.Status != InvoiceStatus.Paid && invoice.Status != InvoiceStatus.Adjusted) throw new MedSyncException("Only fully paid or insurer-authorized invoices can be dispensed.", 422, "payment_required");
        var encounter = await db.Encounters.SingleAsync(x => x.Id == invoice.EncounterId, ct);
        if (encounter.DoctorUserId == currentUser.UserId || invoice.CreatedByUserId == currentUser.UserId)
            Forbidden("The prescriber or cashier cannot dispense the same encounter.");
        if (await db.Dispenses.AnyAsync(x => x.InvoiceId == invoiceId && x.Status == DispenseStatus.Completed, ct)) Conflict("Dispensing for this invoice is already complete.");

        var dispense = new Dispense { InvoiceId = invoice.Id, DispensedByUserId = currentUser.UserId, Status = request.Finalize ? DispenseStatus.Completed : DispenseStatus.Partial, FinalizedAtUtc = request.Finalize ? DateTimeOffset.UtcNow : null, OrganizationId = OrgId(), HospitalId = HospitalId() };
        foreach (var requested in request.Items)
        {
            var invoiceLine = invoice.Lines.SingleOrDefault(x => x.Id == requested.InvoiceLineId) ?? throw new MedSyncException("Dispensed item is not on this invoice.", 422, "invoice_mismatch");
            var previouslyDispensed = await db.DispenseLines.Where(x => x.InvoiceLineId == invoiceLine.Id).SumAsync(x => (int?)x.QuantityDispensed, ct) ?? 0;
            if (previouslyDispensed + requested.QuantityDispensed > invoiceLine.Quantity) BadRequest("Dispensed quantity exceeds the invoiced quantity.");
            var batch = await db.InventoryBatches.SingleOrDefaultAsync(x => x.Id == requested.InventoryBatchId, ct) ?? NotFound<InventoryBatch>();
            if (batch.CatalogueItemId != invoiceLine.CatalogueItemId) BadRequest("Inventory batch does not match the invoiced item.");
            if (batch.ExpiryDate < DateOnly.FromDateTime(DateTime.UtcNow)) Conflict("Expired stock cannot be dispensed.");
            if (batch.QuantityOnHand < requested.QuantityDispensed) Conflict("Insufficient stock for this batch.");
            batch.QuantityOnHand -= requested.QuantityDispensed;
            batch.Version++;
            dispense.Lines.Add(new DispenseLine { DispenseId = dispense.Id, InvoiceLineId = invoiceLine.Id, InventoryBatchId = batch.Id, QuantityDispensed = requested.QuantityDispensed, OrganizationId = OrgId(), HospitalId = HospitalId() });
            db.StockTransactions.Add(new StockTransaction { InventoryBatchId = batch.Id, CatalogueItemId = batch.CatalogueItemId, QuantityDelta = -requested.QuantityDispensed, Reason = "Patient dispensing", ReferenceId = dispense.Id, PerformedByUserId = currentUser.UserId, OrganizationId = OrgId(), HospitalId = HospitalId() });
        }
        db.Dispenses.Add(dispense);

        if (request.Finalize)
        {
            long refundAmount = 0;
            foreach (var line in invoice.Lines)
            {
                var previous = await db.DispenseLines.Where(x => x.InvoiceLineId == line.Id).SumAsync(x => (int?)x.QuantityDispensed, ct) ?? 0;
                var current = request.Items.Where(x => x.InvoiceLineId == line.Id).Sum(x => x.QuantityDispensed);
                refundAmount = checked(refundAmount + Math.Max(0, line.Quantity - previous - current) * line.UnitAmountMinor);
            }
            if (refundAmount > 0)
            {
                var credit = new CreditNote { InvoiceId = invoice.Id, Number = $"CRN-{DateTimeOffset.UtcNow:yyyyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}", AmountMinor = refundAmount, Reason = "Paid items not dispensed", OrganizationId = OrgId(), HospitalId = HospitalId() };
                db.CreditNotes.Add(credit);
                db.Refunds.Add(new Refund { PatientId = invoice.PatientId, InvoiceId = invoice.Id, CreditNoteId = credit.Id, AmountMinor = refundAmount, Currency = invoice.Currency, OrganizationId = OrgId(), HospitalId = HospitalId() });
                invoice.Status = InvoiceStatus.Adjusted;
                db.RuleFindings.Add(new RuleFinding { OrganizationId = OrgId(), HospitalId = HospitalId(), EntityType = nameof(Invoice), EntityId = invoice.Id, RuleCode = "BILLED_NOT_DISPENSED", Severity = "High", Message = "Paid items were not fully dispensed; a refund obligation was created.", BlocksAction = false });
            }
            else invoice.Status = InvoiceStatus.Closed;
        }
        EnqueueRisk("Dispense", dispense.Id, new { invoice.PatientId, InvoiceId = invoice.Id, invoice.TotalAmountMinor, request.Finalize, DispensedByUserId = currentUser.UserId, CashierUserId = invoice.CreatedByUserId, PrescriberUserId = encounter.DoctorUserId });
        Audit("Dispense.Recorded", dispense);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new MedSyncException("Inventory changed while dispensing. Reload the batch and retry.", 409, "inventory_concurrency"); }
        return dispense;
    }

    public async Task<Refund> SettleRefundAsync(Guid refundId, SettleRefundRequest request, CancellationToken ct)
    {
        Require(Roles.Cashier);
        var refund = await db.Refunds.SingleOrDefaultAsync(x => x.Id == refundId, ct) ?? NotFound<Refund>();
        if (refund.Status != RefundStatus.Pending) Conflict("This refund is no longer pending.");
        refund.Status = RefundStatus.Settled;
        refund.SettledByUserId = currentUser.UserId;
        refund.SettledAtUtc = DateTimeOffset.UtcNow;
        refund.SettlementReference = request.SettlementReference.Trim();
        Audit("Refund.Settled", refund);
        await db.SaveChangesAsync(ct);
        return refund;
    }

    public async Task<Complaint> CreateComplaintAsync(CreateComplaintRequest request, CancellationToken ct)
    {
        Require(Roles.Patient);
        var patientId = await CurrentPatientId(ct);
        if (request.InvoiceId.HasValue && !await db.Invoices.IgnoreQueryFilters().AnyAsync(x => x.Id == request.InvoiceId && x.PatientId == patientId, ct)) Forbidden();
        var complaint = new Complaint { PatientId = patientId, HospitalId = request.HospitalId, InvoiceId = request.InvoiceId, Subject = request.Subject.Trim(), Description = request.Description.Trim() };
        db.Complaints.Add(complaint);
        EnqueueRisk("Complaint", complaint.Id, new { patientId, request.HospitalId, request.InvoiceId, request.Subject });
        Audit("Complaint.Created", complaint.Id, nameof(Complaint), null, request.HospitalId);
        await db.SaveChangesAsync(ct);
        return complaint;
    }

    public async Task<PagedResult<ReviewCase>> GetReviewsAsync(int page, int pageSize, CancellationToken ct)
    {
        RequireAny(Roles.HospitalAdmin, Roles.GovernmentReviewer);
        (page, pageSize) = Page(page, pageSize);
        var query = db.ReviewCases.AsNoTracking();
        if (currentUser.IsInRole(Roles.HospitalAdmin)) query = query.Where(x => x.HospitalId == currentUser.HospitalId);
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<ReviewCase> ResolveReviewAsync(Guid reviewId, ResolveReviewRequest request, CancellationToken ct)
    {
        RequireAny(Roles.HospitalAdmin, Roles.GovernmentReviewer);
        if (request.Outcome == ReviewOutcome.None) BadRequest("A review outcome is required.");
        var review = await db.ReviewCases.SingleOrDefaultAsync(x => x.Id == reviewId, ct) ?? NotFound<ReviewCase>();
        if (review.Status == ReviewStatus.Resolved) Conflict("This review is already resolved.");
        review.Status = ReviewStatus.Resolved;
        review.Outcome = request.Outcome;
        review.ResolvedByUserId = currentUser.UserId;
        review.ResolutionNote = request.Note.Trim();
        Audit("Review.Resolved", review.Id, nameof(ReviewCase), review.OrganizationId, review.HospitalId);
        await db.SaveChangesAsync(ct);
        return review;
    }

    public async Task<GovernmentAccessGrant> GrantPatientAccessAsync(Guid reviewId, GrantPatientAccessRequest request, CancellationToken ct)
    {
        Require(Roles.HospitalAdmin);
        if (request.Hours is < 1 or > 168) BadRequest("Access duration must be between 1 and 168 hours.");
        var review = await db.ReviewCases.SingleOrDefaultAsync(x => x.Id == reviewId, ct) ?? NotFound<ReviewCase>();
        if (review.HospitalId != HospitalId()) Forbidden("Hospital administrators can only approve access to their own cases.");
        var reviewerMembership = await db.UserMemberships.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.UserId == request.ReviewerUserId && x.IsActive, ct);
        if (reviewerMembership is null || !reviewerMembership.RolesCsv.Split(',').Contains(Roles.GovernmentReviewer)) BadRequest("The selected user is not an active government reviewer.");
        var patientId = await ResolveReviewPatientId(review, ct);
        var grant = new GovernmentAccessGrant
        {
            ReviewerUserId = request.ReviewerUserId,
            ReviewCaseId = review.Id,
            PatientId = patientId,
            Reason = request.Reason.Trim(),
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(request.Hours),
            ApprovedByUserId = currentUser.UserId
        };
        review.AssignedToUserId = request.ReviewerUserId;
        review.Status = ReviewStatus.Assigned;
        db.GovernmentAccessGrants.Add(grant);
        Audit("GovernmentPatientAccess.Granted", grant.Id, nameof(GovernmentAccessGrant), review.OrganizationId, review.HospitalId);
        await db.SaveChangesAsync(ct);
        return grant;
    }

    public async Task<object> GetReviewEvidenceAsync(Guid reviewId, CancellationToken ct)
    {
        RequireAny(Roles.HospitalAdmin, Roles.GovernmentReviewer);
        var review = await db.ReviewCases.AsNoTracking().SingleOrDefaultAsync(x => x.Id == reviewId, ct) ?? NotFound<ReviewCase>();
        if (currentUser.IsInRole(Roles.HospitalAdmin) && review.HospitalId != HospitalId()) Forbidden();
        var patientId = await ResolveReviewPatientId(review, ct);
        var patient = await db.Patients.AsNoTracking().SingleAsync(x => x.Id == patientId, ct);
        var mayIdentify = currentUser.IsInRole(Roles.HospitalAdmin) || await db.GovernmentAccessGrants.AsNoTracking().AnyAsync(x => x.ReviewCaseId == reviewId && x.PatientId == patientId && x.ReviewerUserId == currentUser.UserId && x.ExpiresAtUtc > DateTimeOffset.UtcNow, ct);
        var assessment = await db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(x => x.EntityType == review.EntityType && x.EntityId == review.EntityId, ct);
        var findings = await db.RuleFindings.AsNoTracking().Where(x => x.EntityType == review.EntityType && x.EntityId == review.EntityId).ToListAsync(ct);
        Audit(mayIdentify ? "ReviewEvidence.IdentifiableViewed" : "ReviewEvidence.PseudonymousViewed", review.Id, nameof(ReviewCase), review.OrganizationId, review.HospitalId);
        await db.SaveChangesAsync(ct);
        object patientEvidence;
        if (mayIdentify)
            patientEvidence = new { Id = patient.Id.ToString(), patient.MedSyncNumber, patient.FirstName, patient.LastName, DateOfBirth = patient.DateOfBirth.ToString("yyyy-MM-dd"), patient.Sex };
        else
            patientEvidence = new { Id = Pseudonym(patient.Id), MedSyncNumber = (string?)null, FirstName = (string?)null, LastName = (string?)null, DateOfBirth = (string?)null, Sex = patient.Sex };
        return new
        {
            Review = review,
            Patient = patientEvidence,
            IsIdentifiable = mayIdentify,
            RiskAssessment = assessment,
            RuleFindings = findings
        };
    }

    public async Task<PagedResult<AuditEvent>> GetAuditEventsAsync(int page, int pageSize, CancellationToken ct)
    {
        RequireAny(Roles.HospitalAdmin, Roles.GovernmentReviewer, Roles.SystemAdmin);
        (page, pageSize) = Page(page, pageSize);
        var query = db.AuditEvents.AsNoTracking();
        if (currentUser.IsInRole(Roles.HospitalAdmin)) query = query.Where(x => x.HospitalId == currentUser.HospitalId);
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<object> GetPatientCareActivityAsync(CancellationToken ct)
    {
        Require(Roles.Patient);
        var patientId = await CurrentPatientId(ct);
        var encounters = await db.Encounters.IgnoreQueryFilters().AsNoTracking().Where(x => x.PatientId == patientId).OrderByDescending(x => x.CreatedAtUtc).Take(20).Select(x => new { x.Id, x.HospitalId, x.Reason, x.Status, x.CreatedAtUtc }).ToListAsync(ct);
        var pendingRefundMinor = await db.Refunds.IgnoreQueryFilters().Where(x => x.PatientId == patientId && x.Status == RefundStatus.Pending).SumAsync(x => (long?)x.AmountMinor, ct) ?? 0;
        return new { PatientId = patientId, Encounters = encounters, PendingRefundMinor = pendingRefundMinor, Currency = "NGN" };
    }

    public async Task<PagedResult<Invoice>> GetMyInvoicesAsync(int page, int pageSize, CancellationToken ct)
    {
        Require(Roles.Patient);
        (page, pageSize) = Page(page, pageSize);
        var patientId = await CurrentPatientId(ct);
        var query = db.Invoices.IgnoreQueryFilters().AsNoTracking().Include(x => x.Lines).Where(x => x.PatientId == patientId);
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<PagedResult<Refund>> GetMyRefundsAsync(int page, int pageSize, CancellationToken ct)
    {
        Require(Roles.Patient);
        (page, pageSize) = Page(page, pageSize);
        var patientId = await CurrentPatientId(ct);
        var query = db.Refunds.IgnoreQueryFilters().AsNoTracking().Where(x => x.PatientId == patientId);
        var total = await query.LongCountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    private async Task<Encounter> OwnedEncounter(Guid id, CancellationToken ct) => await db.Encounters.SingleOrDefaultAsync(x => x.Id == id, ct) ?? NotFound<Encounter>();
    private async Task<Guid> CurrentPatientId(CancellationToken ct) => (await db.Patients.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == currentUser.UserId, ct) ?? NotFound<Patient>()).Id;
    private async Task<Guid> ResolveReviewPatientId(ReviewCase review, CancellationToken ct) => review.EntityType switch
    {
        "Invoice" => (await db.Invoices.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == review.EntityId, ct)).PatientId,
        "Payment" => await db.Payments.IgnoreQueryFilters().Where(x => x.Id == review.EntityId).Join(db.Invoices.IgnoreQueryFilters(), p => p.InvoiceId, i => i.Id, (_, i) => i.PatientId).SingleAsync(ct),
        "Dispense" => await db.Dispenses.IgnoreQueryFilters().Where(x => x.Id == review.EntityId).Join(db.Invoices.IgnoreQueryFilters(), d => d.InvoiceId, i => i.Id, (_, i) => i.PatientId).SingleAsync(ct),
        "Prescription" => await db.Prescriptions.IgnoreQueryFilters().Where(x => x.Id == review.EntityId).Join(db.Encounters.IgnoreQueryFilters(), p => p.EncounterId, e => e.Id, (_, e) => e.PatientId).SingleAsync(ct),
        "Complaint" => (await db.Complaints.AsNoTracking().SingleAsync(x => x.Id == review.EntityId, ct)).PatientId,
        _ => throw new MedSyncException("This review type has no patient-level evidence.", 422, "patient_evidence_unavailable")
    };
    private static string Pseudonym(Guid patientId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("medsync:" + patientId))).ToLowerInvariant()[..16];
    private void EnqueueRisk(string entityType, Guid entityId, object features)
    {
        var request = new RiskScoreRequest(currentUser.CorrelationId + ":" + entityId.ToString("N"), entityType, entityId, currentUser.OrganizationId, currentUser.HospitalId,
            JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(features))!);
        db.OutboxMessages.Add(new OutboxMessage { Type = "RiskScoreRequested", PayloadJson = JsonSerializer.Serialize(request), CorrelationId = request.CorrelationId });
    }

    private void Audit(string action, Entity entity) => Audit(action, entity.Id, entity.GetType().Name, currentUser.OrganizationId, currentUser.HospitalId);
    private void Audit(string action, Guid? entityId, string entityType, Guid? organizationId, Guid? hospitalId) =>
        db.AuditEvents.Add(new AuditEvent { OrganizationId = organizationId, HospitalId = hospitalId, UserId = currentUser.UserId == Guid.Empty ? null : currentUser.UserId, Action = action, EntityType = entityType, EntityId = entityId, CorrelationId = currentUser.CorrelationId });
    private Guid OrgId() => currentUser.OrganizationId ?? throw new MedSyncException("An active organization is required.", 403, "organization_required");
    private Guid HospitalId() => currentUser.HospitalId ?? throw new MedSyncException("An active hospital is required.", 403, "hospital_required");
    private void RequireHospitalRole(params string[] roles) { RequireAny(roles); _ = HospitalId(); }
    private void Require(string role) { if (!currentUser.IsInRole(role)) Forbidden(); }
    private void RequireAny(params string[] roles) { if (!roles.Any(currentUser.IsInRole)) Forbidden(); }
    private static (int Page, int PageSize) Page(int page, int pageSize) => (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
    private static void ValidateMoney(long min, long reference, long max) { if (min < 0 || min > reference || reference > max || max <= 0) BadRequest("Price values must satisfy 0 ≤ minimum ≤ reference ≤ maximum."); }
    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static T NotFound<T>() => throw new MedSyncException($"{typeof(T).Name} was not found.", 404, "not_found");
    [DoesNotReturn] private static void BadRequest(string message) => throw new MedSyncException(message, 400, "validation_error");
    [DoesNotReturn] private static void Conflict(string message) => throw new MedSyncException(message, 409, "conflict");
    [DoesNotReturn] private static void Forbidden(string message = "You are not authorized to perform this action.") => throw new MedSyncException(message, 403, "forbidden");
}
