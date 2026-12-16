using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Criteria
{
    public int Id { get; set; }
    public int HackathonId { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = "";
    public int MaxScore { get; set; } = 10;
    public decimal Weight { get; set; } = 1;
}
