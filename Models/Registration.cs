using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class Registration
{
    public int HackathonId { get; set; }
    public Hackathon Hackathon { get; set; } = null!;
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
    [MaxLength(32)] public string Code { get; set; } = "";
    public DateTime RegisteredAt { get; set; }
    public DateTime? CheckedInAt { get; set; }
}
