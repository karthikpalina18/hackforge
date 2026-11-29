using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class AuditEntry
{
    public long Id { get; set; }
    public int ActorId { get; set; }
    [MaxLength(100)] public string Action { get; set; } = "";
    [MaxLength(220)] public string Route { get; set; } = "";
    public int StatusCode { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}
