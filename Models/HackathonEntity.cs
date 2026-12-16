using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Hackathon
{
    public int Id { get; set; }

    [MaxLength(160)]
    public string Title { get; set; } = "";

    [MaxLength(2000)]
    public string Description { get; set; } = "";

    [MaxLength(120)]
    public string Location { get; set; } = "Online";

    [MaxLength(80)]
    public string Category { get; set; } = "General";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime RegistrationDeadline { get; set; }
    public int OrganizerId { get; set; }
    public AppUser? Organizer { get; set; }
    public bool IsPublished { get; set; } = true;
}
