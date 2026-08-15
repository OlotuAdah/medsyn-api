using MediatR;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/prescriptions"), Authorize(Roles = Roles.Cashier)]
public sealed class PrescriptionsBillingController(ISender sender) : ControllerBase
{
    [HttpPost("{prescriptionId:guid}/invoices")]
    public async Task<ActionResult<Invoice>> CreateInvoice(Guid prescriptionId, CreateInvoiceRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreateInvoiceCommand(prescriptionId, request), ct));
}

[ApiController, Route("api/v1/invoices"), Authorize]
public sealed class InvoicesController(ISender sender) : ControllerBase
{
    [HttpGet("{invoiceId:guid}")]
    public async Task<ActionResult<Invoice>> Get(Guid invoiceId, CancellationToken ct) => Ok(await sender.Send(new GetInvoiceQuery(invoiceId), ct));
    [HttpPost("{invoiceId:guid}/payments"), Authorize(Roles = Roles.Cashier)]
    public async Task<ActionResult<Payment>> Pay(Guid invoiceId, RecordPaymentRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new RecordPaymentCommand(invoiceId, request), ct));
    [HttpPost("{invoiceId:guid}/dispenses"), Authorize(Roles = Roles.Pharmacy)]
    public async Task<ActionResult<Dispense>> Dispense(Guid invoiceId, DispenseInvoiceRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new DispenseInvoiceCommand(invoiceId, request), ct));
}

[ApiController, Route("api/v1/invoice-lines"), Authorize(Roles = Roles.Cashier)]
public sealed class InvoiceLinesController(ISender sender) : ControllerBase
{
    [HttpPut("{invoiceLineId:guid}/price")]
    public async Task<ActionResult<InvoiceLine>> CorrectPrice(Guid invoiceLineId, CorrectInvoiceLinePriceRequest request, CancellationToken ct) => Ok(await sender.Send(new CorrectInvoiceLinePriceCommand(invoiceLineId, request), ct));
    [HttpPost("{invoiceLineId:guid}/price-exception-requests")]
    public async Task<ActionResult<PriceExceptionRequest>> RequestException(Guid invoiceLineId, PriceExceptionRequestDto request, CancellationToken ct) => Created(string.Empty, await sender.Send(new RequestPriceExceptionCommand(invoiceLineId, request), ct));
}

[ApiController, Route("api/v1/government/price-exception-requests"), Authorize(Roles = Roles.GovernmentReviewer)]
public sealed class PriceExceptionsController(ISender sender) : ControllerBase
{
    [HttpPost("{requestId:guid}/decision")]
    public async Task<ActionResult<PriceExceptionRequest>> Decide(Guid requestId, DecidePriceExceptionRequest request, CancellationToken ct) => Ok(await sender.Send(new DecidePriceExceptionCommand(requestId, request), ct));
}

[ApiController, Route("api/v1/pharmacy"), Authorize(Roles = Roles.Pharmacy)]
public sealed class PharmacyController(ISender sender) : ControllerBase
{
    [HttpGet("dispensing-queue")]
    public async Task<ActionResult<PagedResult<Invoice>>> Queue([FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetDispensingQueueQuery(page, pageSize), ct));
    [HttpGet("inventory")]
    public async Task<ActionResult<PagedResult<InventoryBatch>>> Inventory([FromQuery] Guid? catalogueItemId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => Ok(await sender.Send(new GetInventoryQuery(catalogueItemId, page, pageSize), ct));
}

[ApiController, Route("api/v1/refunds"), Authorize(Roles = Roles.Cashier)]
public sealed class RefundsController(ISender sender) : ControllerBase
{
    [HttpPost("{refundId:guid}/settle")]
    public async Task<ActionResult<Refund>> Settle(Guid refundId, SettleRefundRequest request, CancellationToken ct) => Ok(await sender.Send(new SettleRefundCommand(refundId, request), ct));
}
