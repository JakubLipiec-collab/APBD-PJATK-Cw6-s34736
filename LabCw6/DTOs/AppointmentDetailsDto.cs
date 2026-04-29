namespace LabCw6.DTOs;

public class AppointmentDetailsDto : AppointmentListDto
{
    public string PatientPhone { get; set; } = string.Empty;
    public string DoctorLicenseNumber { get; set; } = string.Empty;
    public string InternalNotes { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}