using LabCw6.DTOs;
using LabCw6.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace LabCw6.Services;

public class AppointmentService(IConfiguration configuration) : IAppointmentsService
{
    public async Task<IEnumerable<AppointmentListDto>> GetAllAsync(string?  status, string? patientLastName, CancellationToken cancellationToken)
    {
        var appointments = new List<AppointmentListDto>();
        await using var command = new SqlCommand();
        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        command.Connection = connection;

        command.CommandText = """
                                    SELECT a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, p.FirstName + N' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail
                                     FROM dbo.Appointments a
                                     JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                                     WHERE (@Status IS NULL OR a.Status = @Status) AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
                                     ORDER BY a.AppointmentDate;
                                 """;
        
        command.Parameters.AddWithValue("@Status", string.IsNullOrEmpty(status) ? DBNull.Value : status);
        command.Parameters.AddWithValue("@PatientLastName", string.IsNullOrEmpty(patientLastName) ? DBNull.Value : patientLastName);
        
        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            appointments.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5),
            });
            
        }
        return appointments;
    }
    
    public async Task<AppointmentDetailsDto> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand();
        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        command.Connection = connection;

        command.CommandText = """
                                 SELECT  a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, a.InternalNotes, a.CreatedAt, p.FirstName + N' ' + p.LastName AS PatientFullName,  p.Email AS PatientEmail, p.PhoneNumber AS PatientPhone, d.LicenseNumber AS DoctorLicenseNumber
                                 FROM dbo.Appointments a
                                 JOIN dbo.Patients p ON a.IdPatient = p.IdPatient
                                 JOIN dbo.Doctors d ON a.IdDoctor = d.IdDoctor
                                 WHERE a.IdAppointment = @IdAppointment;
                              """;
        
        command.Parameters.AddWithValue("@IdAppointment", id);
        
        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new NotFoundException($"Wizyta o id {id} nie istnieje");
        }
        
        return new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            AppointmentDate = reader.GetDateTime(1),
            Status = reader.GetString(2),
            Reason = reader.GetString(3),
            InternalNotes = await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4),
            CreatedAt = reader.GetDateTime(5),
            PatientFullName = reader.GetString(6),
            PatientEmail = reader.GetString(7),
            PatientPhone = reader.GetString(8),
            DoctorLicenseNumber = reader.GetString(9)
        };
    }
    
    public async Task<int> CreateAsync(CreateAppointmentRequestDto appointment, CancellationToken cancellationToken)
    {
        if (appointment.AppointmentDate < DateTime.Now)
            throw new BadRequestException("Termin wizyty nie może być w przeszłości.");

        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        await connection.OpenAsync(cancellationToken);
        
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new SqlCommand();
        command.Connection = connection;
        command.Transaction = (SqlTransaction)transaction;
        
        try
        {
            command.CommandText = "SELECT IsActive FROM dbo.Patients WHERE IdPatient = @IdPatient";
            command.Parameters.AddWithValue("@IdPatient", appointment.IdPatient);
            var patientActive = await command.ExecuteScalarAsync(cancellationToken);
            if (patientActive is null || !(bool)patientActive)
                throw new BadRequestException("Pacjent nie istnieje lub jest nieaktywny.");
            
            command.CommandText = "SELECT IsActive FROM dbo.Doctors WHERE IdDoctor = @IdDoctor";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("@IdDoctor", appointment.IdDoctor);
            var doctorActive = await command.ExecuteScalarAsync(cancellationToken);
            if (doctorActive is null || !(bool)doctorActive)
                throw new BadRequestException("Lekarz nie istnieje lub jest nieaktywny.");
            
            command.CommandText = """
                                  SELECT 1 FROM dbo.Appointments 
                                  WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND Status != 'Cancelled'
                                  """;
            command.Parameters.AddWithValue("@AppointmentDate", appointment.AppointmentDate);
            var conflict = await command.ExecuteScalarAsync(cancellationToken);
            if (conflict is not null)
                throw new ConflictException("Lekarz ma już zaplanowaną wizytę w tym terminie.");
            
            command.CommandText = """
                                  INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                                  OUTPUT INSERTED.IdAppointment
                                  VALUES (@IdPatient, @IdDoctor, @AppointmentDate, 'Scheduled', @Reason)
                                  """;
            command.Parameters.AddWithValue("@IdPatient", appointment.IdPatient);
            command.Parameters.AddWithValue("@Reason", appointment.Reason);
            var newId = (int)(await command.ExecuteScalarAsync(cancellationToken))!;
            await transaction.CommitAsync(cancellationToken);
            return newId;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
    
    public async Task UpdateAsync(int id, UpdateAppointmentRequestDto appointment, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        await connection.OpenAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new SqlCommand();
        command.Connection = connection;
        command.Transaction = (SqlTransaction)transaction;

        try
        {
            command.CommandText = "SELECT Status, AppointmentDate FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
            command.Parameters.AddWithValue("@IdAppointment", id);
            
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                if (!await reader.ReadAsync(cancellationToken))
                    throw new NotFoundException($"Wizyta o id {id} nie istnieje.");

                var currentStatus = reader.GetString(0);
                var currentDate = reader.GetDateTime(1);

                if (currentStatus == "Completed" && currentDate != appointment.AppointmentDate)
                    throw new BadRequestException("Nie można zmieniać daty zakończonej wizyty.");
            }
            
            command.CommandText = """
                                  SELECT 1 FROM dbo.Appointments 
                                  WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate 
                                    AND Status != 'Cancelled' AND IdAppointment != @IdAppointment
                                  """;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("@IdDoctor", appointment.IdDoctor);
            command.Parameters.AddWithValue("@AppointmentDate", appointment.AppointmentDate);
            command.Parameters.AddWithValue("@IdAppointment", id);
            
            var conflict = await command.ExecuteScalarAsync(cancellationToken);
            if (conflict is not null)
                throw new ConflictException("Lekarz ma już inną wizytę w tym terminie.");
            
            command.CommandText = """
                                  UPDATE dbo.Appointments
                                  SET IdPatient = @IdPatient, IdDoctor = @IdDoctor, AppointmentDate = @AppointmentDate, 
                                      Status = @Status, Reason = @Reason, InternalNotes = @InternalNotes
                                  WHERE IdAppointment = @IdAppointment
                                  """;
            command.Parameters.AddWithValue("@IdPatient", appointment.IdPatient);
            command.Parameters.AddWithValue("@Status", appointment.Status);
            command.Parameters.AddWithValue("@Reason", appointment.Reason);
            command.Parameters.AddWithValue("@InternalNotes", string.IsNullOrEmpty(appointment.InternalNotes) ? DBNull.Value : appointment.InternalNotes);

            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
    
    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("Default"));
        await using var command = new SqlCommand();
        command.Connection = connection;

        await connection.OpenAsync(cancellationToken);

        command.CommandText = "SELECT Status FROM dbo.Appointments WHERE IdAppointment = @Id";
        command.Parameters.AddWithValue("@Id", id);

        var statusObj = await command.ExecuteScalarAsync(cancellationToken);
        
        if (statusObj is null)
            throw new NotFoundException($"Wizyta o id {id} nie istnieje.");

        if (statusObj.ToString() == "Completed")
            throw new ConflictException("Nie można usunąć zrealizowanej wizyty (Completed).");

        command.CommandText = "DELETE FROM dbo.Appointments WHERE IdAppointment = @Id";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    
}