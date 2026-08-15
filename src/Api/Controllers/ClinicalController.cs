using MediatR;
using MedSync.Application;
using MedSync.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedSync.Api.Controllers;

[ApiController, Route("api/v1/patients"), Authorize(Roles = $"{Roles.Doctor},{Roles.HospitalAdmin}")]
public sealed class PatientsController(ISender sender) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<Patient>> Create(CreatePatientRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreatePatientCommand(request), ct));
}

[ApiController, Route("api/v1/encounters"), Authorize]
public sealed class EncountersController(ISender sender) : ControllerBase
{
    [HttpPost, Authorize(Roles = Roles.Doctor)]
    public async Task<ActionResult<Encounter>> Create(CreateEncounterRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreateEncounterCommand(request), ct));
    [HttpPost("{encounterId:guid}/diagnoses"), Authorize(Roles = Roles.Doctor)]
    public async Task<ActionResult<Diagnosis>> AddDiagnosis(Guid encounterId, AddDiagnosisRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new AddDiagnosisCommand(encounterId, request), ct));
    [HttpPost("{encounterId:guid}/complete"), Authorize(Roles = Roles.Doctor)]
    public async Task<ActionResult<Encounter>> Complete(Guid encounterId, CancellationToken ct) => Ok(await sender.Send(new CompleteEncounterCommand(encounterId), ct));
    [HttpPost("{encounterId:guid}/test-orders"), Authorize(Roles = Roles.Doctor)]
    public async Task<ActionResult<TestOrder>> OrderTest(Guid encounterId, CreateTestOrderRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreateTestOrderCommand(encounterId, request), ct));
    [HttpPost("{encounterId:guid}/prescriptions"), Authorize(Roles = Roles.Doctor)]
    public async Task<ActionResult<Prescription>> Prescribe(Guid encounterId, CreatePrescriptionRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new CreatePrescriptionCommand(encounterId, request), ct));
}

[ApiController, Route("api/v1/test-orders"), Authorize(Roles = $"{Roles.Laboratory},{Roles.Doctor}")]
public sealed class TestOrdersController(ISender sender) : ControllerBase
{
    [HttpPost("{testOrderId:guid}/results")]
    public async Task<ActionResult<TestResult>> RecordResult(Guid testOrderId, RecordTestResultRequest request, CancellationToken ct) => Created(string.Empty, await sender.Send(new RecordTestResultCommand(testOrderId, request), ct));
}
