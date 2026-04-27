using APBD_Tutorial_7.DTOs;

namespace APBD_Tutorial_7.Services;

public interface IAppointmentsService
{
    Task<IEnumerable<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName);
    Task<AppointmentDetailsDto?> GetAppointmentDetailsAsync(int idAppointment);
    Task<(int StatusCode, string Message, int? NewId)> CreateAppointmentAsync(CreateAppointmentDto request);
    Task<(int StatusCode, string Message)> UpdateAppointmentAsync(int idAppointment, UpdateAppointmentDto request);
    Task<(int StatusCode, string Message)> DeleteAppointmentAsync(int idAppointment);
}