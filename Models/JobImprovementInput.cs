using System.ComponentModel.DataAnnotations;

namespace SpeakUp.Models;

// Draft editing has different requirements from publishing a job.
public sealed class JobImprovementInput
{
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [StringLength(12000)] public string? Description { get; set; }
    [StringLength(12000)] public string? Requirements { get; set; }
    [StringLength(60)] public string? Department { get; set; }
    [StringLength(30)] public string? EmploymentType { get; set; }
    [StringLength(30)] public string? Workplace { get; set; }
    [StringLength(150)] public string? Location { get; set; }
    [StringLength(150)] public string? SalaryRange { get; set; }
    [StringLength(60)] public string? ExperienceLevel { get; set; }
    public Job ToJob() => new() { Title = Title.Trim(), Description = Description?.Trim() ?? "", Requirements = Requirements?.Trim(),
        Department = Department, EmploymentType = EmploymentType, Workplace = Workplace, Location = Location,
        SalaryRange = SalaryRange, ExperienceLevel = ExperienceLevel };
}
