using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Judge
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public int HackathonId { get; set; }
}
