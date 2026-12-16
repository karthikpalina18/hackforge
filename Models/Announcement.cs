using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Announcement
{
    public int Id { get; set; }
    public int HackathonId { get; set; }
    public int AuthorId { get; set; }

    [MaxLength(160)]
    public string Title { get; set; } = "";

    [MaxLength(2500)]
    public string Content { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
