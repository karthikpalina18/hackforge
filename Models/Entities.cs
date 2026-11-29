using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;

public class AppUser
{
    public int Id { get; set; }
    [MaxLength(120)] public string FullName { get; set; } = "";
    [MaxLength(180)] public string Email { get; set; } = "";
    public DateTime? EmailVerifiedAt { get; set; }
    public bool EventAnnouncementsEnabled { get; set; } = true;
    public int SessionVersion { get; set; }
    public string PasswordHash { get; set; } = "";
    [MaxLength(30)] public string Role { get; set; } = "Participant";
    [MaxLength(500)] public string Bio { get; set; } = "";
    [MaxLength(100)] public string PreferredRole { get; set; } = "";
    [MaxLength(150)] public string Interests { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<UserSkill> UserSkills { get; set; } = [];
}
public class Skill { public int Id { get; set; } [MaxLength(80)] public string Name { get; set; } = ""; }
public class UserSkill { public int Id { get; set; } public int UserId { get; set; } public AppUser? User { get; set; } public int SkillId { get; set; } public Skill? Skill { get; set; } public int Level { get; set; } = 3; }
public class Hackathon
{
    public int Id { get; set; } [MaxLength(160)] public string Title { get; set; } = ""; [MaxLength(2000)] public string Description { get; set; } = "";
    [MaxLength(120)] public string Location { get; set; } = "Online"; [MaxLength(80)] public string Category { get; set; } = "General";
    public DateTime StartDate { get; set; } public DateTime EndDate { get; set; } public DateTime RegistrationDeadline { get; set; }
    public int OrganizerId { get; set; } public AppUser? Organizer { get; set; } public bool IsPublished { get; set; } = true;
}
public class Team { public int Id { get; set; } [MaxLength(120)] public string Name { get; set; } = ""; public int HackathonId { get; set; } public Hackathon? Hackathon { get; set; } public int CreatedById { get; set; } public AppUser? CreatedBy { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public List<TeamMember> Members { get; set; } = []; }
public class TeamMember { public int Id { get; set; } public int TeamId { get; set; } public Team? Team { get; set; } public int UserId { get; set; } public AppUser? User { get; set; } [MaxLength(40)] public string Role { get; set; } = "Member"; public DateTime JoinedAt { get; set; } = DateTime.UtcNow; }
public class TeamInvitation { public int Id { get; set; } public int TeamId { get; set; } public Team? Team { get; set; } public int InvitedUserId { get; set; } public AppUser? InvitedUser { get; set; } public int InvitedById { get; set; } public string Status { get; set; } = "Pending"; public DateTime CreatedAt { get; set; } = DateTime.UtcNow; }
public class ProjectIdea { public int Id { get; set; } [MaxLength(160)] public string Title { get; set; } = ""; [MaxLength(2000)] public string Description { get; set; } = ""; public int HackathonId { get; set; } public int CreatedById { get; set; } public int? TeamId { get; set; } public DateTime CreatedAt { get; set; } = DateTime.UtcNow; }
public class Project { public int Id { get; set; } [MaxLength(160)] public string Title { get; set; } = ""; [MaxLength(2500)] public string Description { get; set; } = ""; [MaxLength(500)] public string RepositoryUrl { get; set; } = ""; [MaxLength(500)] public string DemoUrl { get; set; } = ""; [MaxLength(500)] public string VideoUrl { get; set; } = ""; [MaxLength(500)] public string ScreenshotUrl { get; set; } = ""; public int TeamId { get; set; } public Team? Team { get; set; } public DateTime? SubmittedAt { get; set; } public string Status { get; set; } = "Draft"; }
public class Judge { public int Id { get; set; } public int UserId { get; set; } public AppUser? User { get; set; } public int HackathonId { get; set; } }
public class Criteria { public int Id { get; set; } public int HackathonId { get; set; } [MaxLength(100)] public string Name { get; set; } = ""; public int MaxScore { get; set; } = 10; public decimal Weight { get; set; } = 1; }
public class Judging { public int Id { get; set; } public int ProjectId { get; set; } public int JudgeId { get; set; } public string Feedback { get; set; } = ""; public DateTime CreatedAt { get; set; } = DateTime.UtcNow; public List<Score> Scores { get; set; } = []; }
public class Score { public int Id { get; set; } public int JudgingId { get; set; } public Judging? Judging { get; set; } public int CriteriaId { get; set; } public Criteria? Criteria { get; set; } public decimal Value { get; set; } }
public class Announcement { public int Id { get; set; } public int HackathonId { get; set; } public int AuthorId { get; set; } [MaxLength(160)] public string Title { get; set; } = ""; [MaxLength(2500)] public string Content { get; set; } = ""; public DateTime CreatedAt { get; set; } = DateTime.UtcNow; }
