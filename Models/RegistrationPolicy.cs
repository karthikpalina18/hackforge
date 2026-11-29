using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class RegistrationPolicy
{
    public int HackathonId { get; set; }
    [MaxLength(1000)] public string Questions { get; set; } = "";
    public bool RequiresApproval { get; set; }

    public string[] QuestionList() => Questions.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public class RegistrationApplication
{
    public int HackathonId { get; set; }
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string Answers { get; set; } = "[]";
    [MaxLength(12)] public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
