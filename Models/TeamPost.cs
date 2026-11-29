using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class TeamPost
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public int AuthorId { get; set; }
    public AppUser? Author { get; set; }
    [MaxLength(1600)] public string Body { get; set; } = "";
    [MaxLength(500)] public string ResourceUrl { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
