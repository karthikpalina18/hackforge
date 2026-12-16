using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class ProjectIdea
{
    public int Id { get; set; }

    [MaxLength(160)]
    public string Title { get; set; } = "";

    [MaxLength(2000)]
    public string Description { get; set; } = "";
    public int HackathonId { get; set; }
    public int CreatedById { get; set; }
    public int? TeamId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
