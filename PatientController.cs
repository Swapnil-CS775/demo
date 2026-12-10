using Azure;
using ClinicAppointmentManagementSystem.DTOs;
using ClinicAppointmentManagementSystem.Enums;
using ClinicAppointmentManagementSystem.Middleware;
using ClinicAppointmentManagementSystem.Services.Implementations;
using ClinicAppointmentManagementSystem.Services.Interfaces;
using ClinicAppointmentManagementSystem.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicAppointmentManagementSystem.Controllers;

[Authorize(Roles = ClinicRules.Patient), Route("patient")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PatientController : Controller
{
    private readonly IPatientService service;
    private readonly CurrentUserContext current;
    private readonly PatientBlobStore blobs;
    private readonly ILogger<PatientController> logger;

    public PatientController(IPatientService service, CurrentUserContext current,
        PatientBlobStore blobs, ILogger<PatientController> logger)
    {
        this.service = service;
        this.current = current;
        this.blobs = blobs;
        this.logger = logger;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await service.ProfileAsync(current.Id, ct));

    [HttpGet("book")]
    public async Task<IActionResult> Book(long? draftId, int? specialtyId, int? doctorId, DateOnly? day, CancellationToken ct)
    {
        var input = new PatientBookingInput { DraftId = draftId, SpecialtyId = specialtyId, DoctorId = doctorId, Day = day };
        try
        {
            return View(await service.BookingPageAsync(current.Id, input, true, ct));
        }
        catch (ClinicRuleException)
        {
            return NotFound();
        }
    }

    [HttpPost("book")]
    public async Task<IActionResult> SaveBooking(PatientBookingInput input, bool submit, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var id = await service.SaveBookingAsync(current.Id, input, submit, ct);
                TempData["Success"] = submit ? "Appointment submitted." : "Draft saved.";
                return submit ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Drafts));
            }
            catch (ClinicRuleException ex)
            {
                ModelState.AddModelError("", ex.Message);
            }
            catch (InvalidOperationException ex) when (ex.Message == PatientBlobStore.ConfigurationError)
            {
                logger.LogWarning("The patient evidence store is not configured.");
                ModelState.AddModelError("", "PDF uploads are temporarily unavailable.");
            }
            catch (RequestFailedException ex)
            {
                logger.LogWarning("Patient PDF upload failed with storage code {Code}.", ex.ErrorCode);
                ModelState.AddModelError("", "The PDF could not be saved. Try again.");
            }
        }
        try
        {
            if (input.Record is not null)
                ModelState.AddModelError("", "Select the PDF again when you retry.");
            return View(nameof(Book), await service.BookingPageAsync(current.Id, input, false, ct));
        }
        catch (ClinicRuleException)
        {
            return NotFound();
        }
    }

    [HttpGet("drafts")]
    public async Task<IActionResult> Drafts(CancellationToken ct) =>
        View(await service.AppointmentsAsync(current.Id, true, ct));

    [HttpPost("drafts/{id:long}/delete")]
    public async Task<IActionResult> DeleteDraft(long id, CancellationToken ct)
    {
        try
        {
            await service.DeleteDraftAsync(current.Id, id, ct);
            TempData["Success"] = "Draft deleted.";
        }
        catch (ClinicRuleException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Drafts));
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> Appointments(CancellationToken ct) =>
        View(await service.AppointmentsAsync(current.Id, false, ct));

    [HttpGet("appointments/{id:long}")]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        var booking = await service.AppointmentAsync(current.Id, id, ct);
        if (booking is null)
            return NotFound();
        return booking.StatusCode == (byte)AppointmentStatus.Draft
            ? RedirectToAction(nameof(Book), new { draftId = id })
            : View(booking);
    }

    [HttpGet("appointments/{id:long}/status")]
    public async Task<IActionResult> BookingStatus(long id, CancellationToken ct)
    {
        var booking = await service.AppointmentAsync(current.Id, id, ct);
        if (booking is null || booking.StatusCode == (byte)AppointmentStatus.Draft)
            return NotFound();

        return booking.StatusCode == (byte)AppointmentStatus.Processing
            ? NoContent()
            : PartialView(nameof(Details), booking);
    }

    [HttpPost("appointments/{id:long}/cancel")]
    public async Task<IActionResult> RequestCancellation(long id, PatientCancellationInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Enter a cancellation reason of up to 300 characters.";
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            await service.RequestCancellationAsync(current.Id, id, input.Reason, ct);
            TempData["Success"] = "Cancellation requested. The clinic will review it.";
        }
        catch (ClinicRuleException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("appointments/{id:long}/record")]
    public async Task<IActionResult> DownloadRecord(long id, CancellationToken ct)
    {
        var evidence = (await service.AppointmentAsync(current.Id, id, ct))?.AppointmentEvidence;
        if (evidence is null)
            return NotFound();

        try
        {
            var stream = await blobs.OpenPdfAsync(evidence.BlobName, ct);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stream, PatientPdf.ContentType, evidence.OriginalFileName);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return NotFound();
        }
    }

    [HttpGet("profile")]
    public async Task<IActionResult> Profile(CancellationToken ct) =>
        View(await service.ProfileAsync(current.Id, ct));

    [HttpPost("profile")]
    public async Task<IActionResult> Profile(PatientProfileInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(input);
        try
        {
            await service.UpdateProfileAsync(current.Id, input, ct);
            TempData["Success"] = "Profile updated.";
            return RedirectToAction(nameof(Profile));
        }
        catch (ClinicRuleException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return View(input);
        }
    }
}
