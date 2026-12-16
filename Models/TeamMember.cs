using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class TeamMember
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team? Team { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }

    [MaxLength(40)]
    public string Role { get; set; } = "Member";
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}
