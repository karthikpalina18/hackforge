using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Judging
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int JudgeId { get; set; }
    public string Feedback { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Score> Scores { get; set; } = [];
}
