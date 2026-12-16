using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class TeamInvitation
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team? Team { get; set; }
    public int InvitedUserId { get; set; }
    public AppUser? InvitedUser { get; set; }
    public int InvitedById { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
