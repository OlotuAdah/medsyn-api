using MediatR;
using MedSync.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace MedSync.Application;

public sealed record CreateOrganizationCommand(CreateOrganizationRequest Request) : IRequest<Organization>;
public sealed record InviteStaffCommand(Guid HospitalId, InviteStaffRequest Request) : IRequest<UserProfile>;
public sealed record CreateCatalogueItemCommand(CreateCatalogueItemRequest Request) : IRequest<CatalogueItem>;
public sealed record GetCatalogueQuery(string? Search, int Page, int PageSize) : IRequest<PagedResult<CatalogueItem>>;
public sealed record CreatePriceBandCommand(CreatePriceBandRequest Request) : IRequest<PriceBand>;
public sealed record PublishPriceBandCommand(Guid Id) : IRequest<PriceBand>;
public sealed record ExpirePriceBandCommand(Guid Id) : IRequest<PriceBand>;
public sealed record ResolvePriceQuery(ResolvePriceRequest Request) : IRequest<PriceResolution>;
public sealed record CreatePatientCommand(CreatePatientRequest Request) : IRequest<Patient>;
public sealed record CreateEncounterCommand(CreateEncounterRequest Request) : IRequest<Encounter>;
public sealed record AddDiagnosisCommand(Guid EncounterId, AddDiagnosisRequest Request) : IRequest<Diagnosis>;
public sealed record CompleteEncounterCommand(Guid EncounterId) : IRequest<Encounter>;
public sealed record CreateTestOrderCommand(Guid EncounterId, CreateTestOrderRequest Request) : IRequest<TestOrder>;
public sealed record RecordTestResultCommand(Guid TestOrderId, RecordTestResultRequest Request) : IRequest<TestResult>;
public sealed record CreatePrescriptionCommand(Guid EncounterId, CreatePrescriptionRequest Request) : IRequest<Prescription>;
public sealed record CreateInvoiceCommand(Guid PrescriptionId, CreateInvoiceRequest Request) : IRequest<Invoice>;
public sealed record GetInvoiceQuery(Guid InvoiceId) : IRequest<Invoice>;
public sealed record CorrectInvoiceLinePriceCommand(Guid InvoiceLineId, CorrectInvoiceLinePriceRequest Request) : IRequest<InvoiceLine>;
public sealed record RecordPaymentCommand(Guid InvoiceId, RecordPaymentRequest Request) : IRequest<Payment>;
public sealed record RequestPriceExceptionCommand(Guid InvoiceLineId, PriceExceptionRequestDto Request) : IRequest<PriceExceptionRequest>;
public sealed record DecidePriceExceptionCommand(Guid RequestId, DecidePriceExceptionRequest Request) : IRequest<PriceExceptionRequest>;
public sealed record GetDispensingQueueQuery(int Page, int PageSize) : IRequest<PagedResult<Invoice>>;
public sealed record GetInventoryQuery(Guid? CatalogueItemId, int Page, int PageSize) : IRequest<PagedResult<InventoryBatch>>;
public sealed record DispenseInvoiceCommand(Guid InvoiceId, DispenseInvoiceRequest Request) : IRequest<Dispense>;
public sealed record SettleRefundCommand(Guid RefundId, SettleRefundRequest Request) : IRequest<Refund>;
public sealed record CreateComplaintCommand(CreateComplaintRequest Request) : IRequest<Complaint>;
public sealed record GetReviewsQuery(int Page, int PageSize) : IRequest<PagedResult<ReviewCase>>;
public sealed record ResolveReviewCommand(Guid ReviewId, ResolveReviewRequest Request) : IRequest<ReviewCase>;
public sealed record GrantPatientAccessCommand(Guid ReviewId, GrantPatientAccessRequest Request) : IRequest<GovernmentAccessGrant>;
public sealed record GetReviewEvidenceQuery(Guid ReviewId) : IRequest<object>;
public sealed record GetAuditEventsQuery(int Page, int PageSize) : IRequest<PagedResult<AuditEvent>>;
public sealed record GetPatientCareActivityQuery : IRequest<object>;
public sealed record GetMyInvoicesQuery(int Page, int PageSize) : IRequest<PagedResult<Invoice>>;
public sealed record GetMyRefundsQuery(int Page, int PageSize) : IRequest<PagedResult<Refund>>;

public sealed class UseCaseHandlers(IMedSyncService service) :
    IRequestHandler<CreateOrganizationCommand, Organization>, IRequestHandler<InviteStaffCommand, UserProfile>,
    IRequestHandler<CreateCatalogueItemCommand, CatalogueItem>, IRequestHandler<GetCatalogueQuery, PagedResult<CatalogueItem>>,
    IRequestHandler<CreatePriceBandCommand, PriceBand>, IRequestHandler<PublishPriceBandCommand, PriceBand>, IRequestHandler<ExpirePriceBandCommand, PriceBand>, IRequestHandler<ResolvePriceQuery, PriceResolution>,
    IRequestHandler<CreatePatientCommand, Patient>, IRequestHandler<CreateEncounterCommand, Encounter>, IRequestHandler<AddDiagnosisCommand, Diagnosis>, IRequestHandler<CompleteEncounterCommand, Encounter>,
    IRequestHandler<CreateTestOrderCommand, TestOrder>, IRequestHandler<RecordTestResultCommand, TestResult>, IRequestHandler<CreatePrescriptionCommand, Prescription>,
    IRequestHandler<CreateInvoiceCommand, Invoice>, IRequestHandler<GetInvoiceQuery, Invoice>, IRequestHandler<CorrectInvoiceLinePriceCommand, InvoiceLine>, IRequestHandler<RecordPaymentCommand, Payment>,
    IRequestHandler<RequestPriceExceptionCommand, PriceExceptionRequest>, IRequestHandler<DecidePriceExceptionCommand, PriceExceptionRequest>,
    IRequestHandler<GetDispensingQueueQuery, PagedResult<Invoice>>, IRequestHandler<GetInventoryQuery, PagedResult<InventoryBatch>>, IRequestHandler<DispenseInvoiceCommand, Dispense>, IRequestHandler<SettleRefundCommand, Refund>,
    IRequestHandler<CreateComplaintCommand, Complaint>, IRequestHandler<GetReviewsQuery, PagedResult<ReviewCase>>, IRequestHandler<ResolveReviewCommand, ReviewCase>,
    IRequestHandler<GrantPatientAccessCommand, GovernmentAccessGrant>, IRequestHandler<GetReviewEvidenceQuery, object>,
    IRequestHandler<GetAuditEventsQuery, PagedResult<AuditEvent>>, IRequestHandler<GetPatientCareActivityQuery, object>,
    IRequestHandler<GetMyInvoicesQuery, PagedResult<Invoice>>, IRequestHandler<GetMyRefundsQuery, PagedResult<Refund>>
{
    public Task<Organization> Handle(CreateOrganizationCommand r, CancellationToken ct) => service.CreateOrganizationAsync(r.Request, ct);
    public Task<UserProfile> Handle(InviteStaffCommand r, CancellationToken ct) => service.InviteStaffAsync(r.HospitalId, r.Request, ct);
    public Task<CatalogueItem> Handle(CreateCatalogueItemCommand r, CancellationToken ct) => service.CreateCatalogueItemAsync(r.Request, ct);
    public Task<PagedResult<CatalogueItem>> Handle(GetCatalogueQuery r, CancellationToken ct) => service.GetCatalogueAsync(r.Search, r.Page, r.PageSize, ct);
    public Task<PriceBand> Handle(CreatePriceBandCommand r, CancellationToken ct) => service.CreatePriceBandAsync(r.Request, ct);
    public Task<PriceBand> Handle(PublishPriceBandCommand r, CancellationToken ct) => service.PublishPriceBandAsync(r.Id, ct);
    public Task<PriceBand> Handle(ExpirePriceBandCommand r, CancellationToken ct) => service.ExpirePriceBandAsync(r.Id, ct);
    public Task<PriceResolution> Handle(ResolvePriceQuery r, CancellationToken ct) => service.ResolvePriceAsync(r.Request, ct);
    public Task<Patient> Handle(CreatePatientCommand r, CancellationToken ct) => service.CreatePatientAsync(r.Request, ct);
    public Task<Encounter> Handle(CreateEncounterCommand r, CancellationToken ct) => service.CreateEncounterAsync(r.Request, ct);
    public Task<Diagnosis> Handle(AddDiagnosisCommand r, CancellationToken ct) => service.AddDiagnosisAsync(r.EncounterId, r.Request, ct);
    public Task<Encounter> Handle(CompleteEncounterCommand r, CancellationToken ct) => service.CompleteEncounterAsync(r.EncounterId, ct);
    public Task<TestOrder> Handle(CreateTestOrderCommand r, CancellationToken ct) => service.CreateTestOrderAsync(r.EncounterId, r.Request, ct);
    public Task<TestResult> Handle(RecordTestResultCommand r, CancellationToken ct) => service.RecordTestResultAsync(r.TestOrderId, r.Request, ct);
    public Task<Prescription> Handle(CreatePrescriptionCommand r, CancellationToken ct) => service.CreatePrescriptionAsync(r.EncounterId, r.Request, ct);
    public Task<Invoice> Handle(CreateInvoiceCommand r, CancellationToken ct) => service.CreateInvoiceAsync(r.PrescriptionId, r.Request, ct);
    public Task<Invoice> Handle(GetInvoiceQuery r, CancellationToken ct) => service.GetInvoiceAsync(r.InvoiceId, ct);
    public Task<InvoiceLine> Handle(CorrectInvoiceLinePriceCommand r, CancellationToken ct) => service.CorrectInvoiceLinePriceAsync(r.InvoiceLineId, r.Request, ct);
    public Task<Payment> Handle(RecordPaymentCommand r, CancellationToken ct) => service.RecordPaymentAsync(r.InvoiceId, r.Request, ct);
    public Task<PriceExceptionRequest> Handle(RequestPriceExceptionCommand r, CancellationToken ct) => service.RequestPriceExceptionAsync(r.InvoiceLineId, r.Request, ct);
    public Task<PriceExceptionRequest> Handle(DecidePriceExceptionCommand r, CancellationToken ct) => service.DecidePriceExceptionAsync(r.RequestId, r.Request, ct);
    public Task<PagedResult<Invoice>> Handle(GetDispensingQueueQuery r, CancellationToken ct) => service.GetDispensingQueueAsync(r.Page, r.PageSize, ct);
    public Task<PagedResult<InventoryBatch>> Handle(GetInventoryQuery r, CancellationToken ct) => service.GetInventoryAsync(r.CatalogueItemId, r.Page, r.PageSize, ct);
    public Task<Dispense> Handle(DispenseInvoiceCommand r, CancellationToken ct) => service.DispenseInvoiceAsync(r.InvoiceId, r.Request, ct);
    public Task<Refund> Handle(SettleRefundCommand r, CancellationToken ct) => service.SettleRefundAsync(r.RefundId, r.Request, ct);
    public Task<Complaint> Handle(CreateComplaintCommand r, CancellationToken ct) => service.CreateComplaintAsync(r.Request, ct);
    public Task<PagedResult<ReviewCase>> Handle(GetReviewsQuery r, CancellationToken ct) => service.GetReviewsAsync(r.Page, r.PageSize, ct);
    public Task<ReviewCase> Handle(ResolveReviewCommand r, CancellationToken ct) => service.ResolveReviewAsync(r.ReviewId, r.Request, ct);
    public Task<GovernmentAccessGrant> Handle(GrantPatientAccessCommand r, CancellationToken ct) => service.GrantPatientAccessAsync(r.ReviewId, r.Request, ct);
    public Task<object> Handle(GetReviewEvidenceQuery r, CancellationToken ct) => service.GetReviewEvidenceAsync(r.ReviewId, ct);
    public Task<PagedResult<AuditEvent>> Handle(GetAuditEventsQuery r, CancellationToken ct) => service.GetAuditEventsAsync(r.Page, r.PageSize, ct);
    public Task<object> Handle(GetPatientCareActivityQuery r, CancellationToken ct) => service.GetPatientCareActivityAsync(ct);
    public Task<PagedResult<Invoice>> Handle(GetMyInvoicesQuery r, CancellationToken ct) => service.GetMyInvoicesAsync(r.Page, r.PageSize, ct);
    public Task<PagedResult<Refund>> Handle(GetMyRefundsQuery r, CancellationToken ct) => service.GetMyRefundsAsync(r.Page, r.PageSize, ct);
}

public static class ApplicationDependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(typeof(ApplicationDependencyInjection).Assembly));
        return services;
    }
}
