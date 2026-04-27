using Microsoft.Data.SqlClient;
using System.Data;
using APBD_Tutorial_7.DTOs;

namespace APBD_Tutorial_7.Services;

public class AppointmentsService : IAppointmentsService
{
    private readonly string connectionString;

    public AppointmentsService(IConfiguration configuration)
    {
        connectionString = configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Can't find connection string");
    }

    public async Task<IEnumerable<AppointmentListDto>> GetAppointmentsAsync(string? status, string? patientLastName)
    {
        var query = @"
            SELECT 
                a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, 
                p.FirstName + N' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            WHERE 1 = 1 ";

        if (!string.IsNullOrEmpty(status)) query += " AND a.Status = @Status ";
        if (!string.IsNullOrEmpty(patientLastName)) query += " AND p.LastName = @PatientLastName ";
        
        query += " ORDER BY a.AppointmentDate;";

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand();
        command.Connection = connection;
        command.CommandText = query;

        if (!string.IsNullOrEmpty(status))
            command.Parameters.AddWithValue("@Status", status);
        if (!string.IsNullOrEmpty(patientLastName))
            command.Parameters.AddWithValue("@PatientLastName", patientLastName);

        var reader = await command.ExecuteReaderAsync();
        var appointments = new List<AppointmentListDto>();
        
        while (await reader.ReadAsync())
        {
            appointments.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
            });
        }
        
        return appointments;
    }

    public async Task<AppointmentDetailsDto?> GetAppointmentDetailsAsync(int idAppointment)
    {
        var query = @"
            SELECT 
                a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, a.InternalNotes, a.CreatedAt,
                p.FirstName + N' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail, p.PhoneNumber AS PatientPhoneNumber,
                d.FirstName + N' ' + d.LastName AS DoctorFullName, d.LicenseNumber AS DoctorLicenseNumber
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            JOIN dbo.Doctors d ON p.IdPatient = a.IdDoctor
            WHERE a.IdAppointment = @IdAppointment;";

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        var reader = await command.ExecuteReaderAsync();
        
        if (!await reader.ReadAsync())
            return null;

        return new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
            AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
            Status = reader.GetString(reader.GetOrdinal("Status")),
            Reason = reader.GetString(reader.GetOrdinal("Reason")),
            InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes")) ? string.Empty : reader.GetString(reader.GetOrdinal("InternalNotes")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
            PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
            PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
            PatientPhoneNumber = reader.GetString(reader.GetOrdinal("PatientPhoneNumber")),
            DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
            DoctorLicenseNumber = reader.GetString(reader.GetOrdinal("DoctorLicenseNumber"))
        };
    }

    public async Task<(int StatusCode, string Message, int? NewId)> CreateAppointmentAsync(CreateAppointmentDto request)
    {
        if (request.AppointmentDate < DateTime.UtcNow)
            return (400, "Appointment date cannot be in the past", null);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var patientCmd = new SqlCommand("SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient", connection);
        patientCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        var patientActive = await patientCmd.ExecuteScalarAsync();
        if (patientActive == null || !(bool)patientActive)
            return (400, "Patient doesn't exist or is inactive", null);

        var doctorCmd = new SqlCommand("SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor", connection);
        doctorCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        var doctorActive = await doctorCmd.ExecuteScalarAsync();
        if (doctorActive == null || !(bool)doctorActive)
            return (400, "Doctor might not exist or be inactive", null);

        var conflictCmd = new SqlCommand(@"
            SELECT COUNT(1) FROM dbo.Appointments 
            WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND Status != 'Cancelled'", connection);
        conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        conflictCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        
        var conflicts = (int)(await conflictCmd.ExecuteScalarAsync() ?? 0);
        if (conflicts > 0)
            return (409, "The doctor already has an appointment at this exact time", null);

        var insertQuery = @"
            INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
            OUTPUT INSERTED.IdAppointment
            VALUES (@IdPatient, @IdDoctor, @AppointmentDate, N'Scheduled', @Reason);";

        await using var insertCmd = new SqlCommand(insertQuery, connection);
        insertCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        insertCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        insertCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        insertCmd.Parameters.AddWithValue("@Reason", request.Reason);

        var newId = (int)(await insertCmd.ExecuteScalarAsync() ?? 0);

        return (201, "Created", newId);
    }

    public async Task<(int StatusCode, string Message)> UpdateAppointmentAsync(int idAppointment, UpdateAppointmentDto request)
    {
        var validStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
        if (!validStatuses.Contains(request.Status))
            return (400, "Invalid status. Must be Scheduled, Completed, or Cancelled");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var getCmd = new SqlCommand("SELECT Status, AppointmentDate FROM dbo.Appointments WHERE IdAppointment = @IdAppointment", connection);
        getCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        using var reader = await getCmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return (404, "Appointment is not found");

        var currentStatus = reader.GetString(0);
        var currentDate = reader.GetDateTime(1);
        await reader.CloseAsync(); 

        if (currentStatus == "Completed" && currentDate != request.AppointmentDate)
            return (400, "Can't change the date of a completed appointment");

        if (currentDate != request.AppointmentDate)
        {
            var conflictCmd = new SqlCommand(@"
                SELECT COUNT(1) FROM dbo.Appointments 
                WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND IdAppointment != @IdAppointment AND Status != 'Cancelled'", connection);
            conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
            conflictCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
            conflictCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
            
            var conflicts = (int)(await conflictCmd.ExecuteScalarAsync() ?? 0);
            if (conflicts > 0)
                return (409, "The doctor already has an appointment at this time");
        }

        var updateQuery = @"
            UPDATE dbo.Appointments 
            SET IdPatient = @IdPatient, IdDoctor = @IdDoctor, AppointmentDate = @AppointmentDate, 
                Status = @Status, Reason = @Reason, InternalNotes = @InternalNotes
            WHERE IdAppointment = @IdAppointment;";

        await using var updateCmd = new SqlCommand(updateQuery, connection);
        updateCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        updateCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        updateCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        updateCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        updateCmd.Parameters.AddWithValue("@Status", request.Status);
        updateCmd.Parameters.AddWithValue("@Reason", request.Reason);
        updateCmd.Parameters.AddWithValue("@InternalNotes", string.IsNullOrEmpty(request.InternalNotes) ? DBNull.Value : request.InternalNotes);

        await updateCmd.ExecuteNonQueryAsync();
        return (200, "Updated successfully");
    }

    public async Task<(int StatusCode, string Message)> DeleteAppointmentAsync(int idAppointment)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var getCmd = new SqlCommand("SELECT Status FROM dbo.Appointments WHERE IdAppointment = @IdAppointment", connection);
        getCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        var statusObj = await getCmd.ExecuteScalarAsync();
        if (statusObj == null)
            return (404, "Appointment is not found");

        string currentStatus = (string)statusObj;
        if (currentStatus == "Completed")
            return (409, "Can't delete a completed appointment");

        var deleteCmd = new SqlCommand("DELETE FROM dbo.Appointments WHERE IdAppointment = @IdAppointment", connection);
        deleteCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        await deleteCmd.ExecuteNonQueryAsync();

        return (204, "Deleted successfully");
    }
}