using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class EventOptions
{
    public int HackathonId { get; set; }
    [MaxLength(20)] public string Mode { get; set; } = "Online";
    [MaxLength(2000)] public string Tracks { get; set; } = "";
    [MaxLength(4000)] public string Schedule { get; set; } = "";
    [MaxLength(4000)] public string Rules { get; set; } = "";
    [MaxLength(2000)] public string Prizes { get; set; } = "";
    [MaxLength(4000)] public string Faq { get; set; } = "";
    [MaxLength(2000)] public string Sponsors { get; set; } = "";
    public int? RegistrationCapacity { get; set; }
    public int? TeamSizeLimit { get; set; }
    public DateTime? SubmissionDeadline { get; set; }
    public bool AllowLateSubmissions { get; set; }
}

public class EventWaitlistEntry
{
    public int HackathonId { get; set; }
    public int UserId { get; set; }
    public DateTime JoinedAt { get; set; }
}
