using System.Data;
using APBD_Tutorial_7.DTOs;
using APBD_Tutorial_7.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace APBD_Tutorial_7.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AppointmentsController: ControllerBase
{
    private readonly IAppointmentsService appointmentsService;

    public AppointmentsController(IAppointmentsService appointmentsService)
    {
        this.appointmentsService = appointmentsService;
    }
    
    [HttpGet]
    public async Task<IActionResult> GetAppointments([FromQuery] string? status, [FromQuery] string? patientLastName)
    {
        var appointments = await appointmentsService.GetAppointmentsAsync(status, patientLastName);
        return Ok(appointments);
    }

    [HttpGet("{idAppointment}")]
    public async Task<IActionResult> GetAppointmentDetails(int idAppointment)
    {
        var appointment = await appointmentsService.GetAppointmentDetailsAsync(idAppointment);
        
        if (appointment == null) return NotFound($"Appointment with ID {idAppointment} not found.");
        
        return Ok(appointment);
    }

    [HttpPost]
    public async Task<IActionResult> CreateAppointment([FromBody] CreateAppointmentDto request)
    {
        var (statusCode, message, newId) = await appointmentsService.CreateAppointmentAsync(request);

        if (statusCode == 400) return BadRequest(message);
        if (statusCode == 409) return Conflict(message);
        
        return CreatedAtAction(nameof(GetAppointmentDetails), new { idAppointment = newId }, request);
    }

    [HttpPut("{idAppointment}")]
    public async Task<IActionResult> UpdateAppointment(int idAppointment, [FromBody] UpdateAppointmentDto request)
    {
        var (statusCode, message) = await appointmentsService.UpdateAppointmentAsync(idAppointment, request);

        if (statusCode == 400) return BadRequest(message);
        if (statusCode == 404) return NotFound(message);
        if (statusCode == 409) return Conflict(message);
        
        return Ok();
    }

    [HttpDelete("{idAppointment}")]
    public async Task<IActionResult> DeleteAppointment(int idAppointment)
    {
        var (statusCode, message) = await appointmentsService.DeleteAppointmentAsync(idAppointment);

        if (statusCode == 404) return NotFound(message);
        if (statusCode == 409) return Conflict(message);
        
        return NoContent();
    }
}
