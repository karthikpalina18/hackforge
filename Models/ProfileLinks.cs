using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class ProfileLinks
{
    public int UserId { get; set; }
    [MaxLength(500)] public string GitHubUrl { get; set; } = "";
    [MaxLength(500)] public string LinkedInUrl { get; set; } = "";
    [MaxLength(500)] public string AvatarUrl { get; set; } = "";
}
