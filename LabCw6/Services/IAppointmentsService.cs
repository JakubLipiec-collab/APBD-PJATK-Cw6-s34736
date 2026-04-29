using LabCw6.DTOs;

namespace LabCw6.Services;

public interface IAppointmentsService
{
    Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientlastName, CancellationToken cancellationToken);
    Task<AppointmentDetailsDto> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<int> CreateAsync(CreateAppointmentRequestDto appointment, CancellationToken cancellationToken);
    Task UpdateAsync(int id, UpdateAppointmentRequestDto appointment, CancellationToken cancellationToken);
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}