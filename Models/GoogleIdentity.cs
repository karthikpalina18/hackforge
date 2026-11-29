namespace HackForge.Models;

public class GoogleIdentity
{
    public string Subject { get; set; } = "";
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
}
