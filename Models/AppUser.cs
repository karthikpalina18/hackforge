using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class AppUser
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string FullName { get; set; } = "";

    [MaxLength(180)]
    public string Email { get; set; } = "";
    public DateTime? EmailVerifiedAt { get; set; }
    public bool EventAnnouncementsEnabled { get; set; } = true;
    public int SessionVersion { get; set; }
    public string PasswordHash { get; set; } = "";

    [MaxLength(30)]
    public string Role { get; set; } = "Participant";

    [MaxLength(500)]
    public string Bio { get; set; } = "";

    [MaxLength(100)]
    public string PreferredRole { get; set; } = "";

    [MaxLength(150)]
    public string Interests { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<UserSkill> UserSkills { get; set; } = [];
}
