using System.ComponentModel.DataAnnotations;

namespace LabCw6.DTOs;

public class UpdateAppointmentRequestDto
{
    [Required]
    public int IdPatient { get; set; }
    [Required]
    public int IdDoctor { get; set; }
    [Required]
    public DateTime AppointmentDate { get; set; }
    [Required, StringLength(30)]
    public string Status { get; set; } = string.Empty;
    [Required,  StringLength(250)]
    public string Reason { get; set; } = string.Empty;
    [Required,   StringLength(500)]
    public string? InternalNotes { get; set; } = string.Empty;
}