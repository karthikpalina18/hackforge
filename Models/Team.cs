using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Team
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = "";
    public int HackathonId { get; set; }
    public Hackathon? Hackathon { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<TeamMember> Members { get; set; } = [];
}
