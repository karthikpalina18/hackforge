using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class EventQuestion
{
    public int Id { get; set; }
    public int HackathonId { get; set; }
    public int AuthorId { get; set; }
    [MaxLength(600)] public string Question { get; set; } = "";
    [MaxLength(1500)] public string Answer { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
