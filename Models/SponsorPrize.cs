using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class SponsorPrize
{
    public int Id { get; set; }
    public int HackathonId { get; set; }
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(120)] public string Sponsor { get; set; } = "";
    [MaxLength(1200)] public string Challenge { get; set; } = "";
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
}
