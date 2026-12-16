using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Project
{
    public int Id { get; set; }

    [MaxLength(160)]
    public string Title { get; set; } = "";

    [MaxLength(2500)]
    public string Description { get; set; } = "";

    [MaxLength(500)]
    public string RepositoryUrl { get; set; } = "";

    [MaxLength(500)]
    public string DemoUrl { get; set; } = "";

    [MaxLength(500)]
    public string VideoUrl { get; set; } = "";

    [MaxLength(500)]
    public string ScreenshotUrl { get; set; } = "";
    public int TeamId { get; set; }
    public Team? Team { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public string Status { get; set; } = "Draft";
}
