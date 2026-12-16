using HackForge.Services;
using System.Security.Claims;
using HackForge.Data;
using HackForge.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Controllers;
[ApiController, Route("api")]
public class PlatformController(HackForgeDbContext db) : ControllerBase
{
    int Me => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    bool AdminOrOrganizer => User.IsInRole("Administrator") || User.IsInRole("Organizer");

    [HttpGet("users/me"), Authorize]
    public async Task<IActionResult> MeProfile()
    {
        var u = await db.Users.Include(x => x.UserSkills).ThenInclude(x => x.Skill).FirstAsync(x => x.Id == Me);
        return Ok(new { id = u.Id, name = u.FullName, email = u.Email, role = u.Role, bio = u.Bio, preferredRole = u.PreferredRole, interests = u.Interests, skills = u.UserSkills.Select(s => new { id = s.SkillId, name = s.Skill!.Name, level = s.Level }) });
    }

    public record ProfileDto(string? Bio, string? PreferredRole, string? Interests);
    [HttpPut("users/me"), Authorize]
    public async Task<IActionResult> UpdateProfile(ProfileDto d)
    {
        var u = await db.Users.FindAsync(Me);
        u!.Bio = d.Bio ?? "";
        u.PreferredRole = d.PreferredRole ?? "";
        u.Interests = d.Interests ?? "";
        await db.SaveChangesAsync();
        return Ok(new { message = "Profile updated." });
    }

    [HttpGet("users"), Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Users() => Ok(await db.Users.Select(u => new { id = u.Id, name = u.FullName, email = u.Email, role = u.Role }).ToListAsync());
    [HttpGet("skills")]
    public async Task<IActionResult> Skills() => Ok(await db.Skills.OrderBy(x => x.Name).ToListAsync());
    public record SkillDto(string Name);
    [HttpPost("skills"), Authorize(Roles = "Administrator,Organizer")]
    public async Task<IActionResult> AddSkill(SkillDto d)
    {
        var n = d.Name.Trim();
        if (n.Length == 0)
            return BadRequest();
        if (await db.Skills.AnyAsync(x => x.Name == n))
            return Conflict();
        var s = new Skill
        {
            Name = n
        };
        db.Skills.Add(s);
        await db.SaveChangesAsync();
        return Ok(s);
    }

    public record UserSkillDto(int SkillId, int Level);
    [HttpPost("users/me/skills"), Authorize]
    public async Task<IActionResult> AddUserSkill(UserSkillDto d)
    {
        if (d.Level < 1 || d.Level > 5 || !await db.Skills.AnyAsync(x => x.Id == d.SkillId))
            return BadRequest();
        var x = await db.UserSkills.FirstOrDefaultAsync(x => x.UserId == Me && x.SkillId == d.SkillId);
        if (x == null)
            db.UserSkills.Add(new UserSkill { UserId = Me, SkillId = d.SkillId, Level = d.Level });
        else
            x.Level = d.Level;
        await db.SaveChangesAsync();
        return Ok(new { message = "Skill saved." });
    }

    [HttpDelete("users/me/skills/{id}"), Authorize]
    public async Task<IActionResult> RemoveSkill(int id)
    {
        var x = await db.UserSkills.FirstOrDefaultAsync(x => x.UserId == Me && x.SkillId == id);
        if (x == null)
            return NotFound();
        db.Remove(x);
        await db.SaveChangesAsync();
        return NoContent();
    }

    public record HackathonDto(string Title, string Description, string Location, string Category, DateTime StartDate, DateTime EndDate, DateTime RegistrationDeadline);
    [HttpGet("hackathons")]
    public async Task<IActionResult> Hackathons() => Ok(await db.Hackathons.Where(x => x.IsPublished).OrderBy(x => x.StartDate).Select(x => new { id = x.Id, title = x.Title, description = x.Description, location = x.Location, category = x.Category, startDate = x.StartDate, endDate = x.EndDate, registrationDeadline = x.RegistrationDeadline, organizer = x.Organizer!.FullName, teams = db.Teams.Count(t => t.HackathonId == x.Id) }).ToListAsync());
    [HttpGet("hackathons/{id}")]
    public async Task<IActionResult> Hackathon(int id)
    {
        var h = await db.Hackathons.Where(x => x.Id == id && x.IsPublished).Select(x => new { x.Id, x.Title, x.Description, x.Location, x.Category, x.StartDate, x.EndDate, x.RegistrationDeadline, x.OrganizerId, x.IsPublished, Organizer = new { x.Organizer!.Id, x.Organizer.FullName } }).FirstOrDefaultAsync();
        return h == null ? NotFound() : Ok(h);
    }

    [HttpPost("hackathons"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> CreateHackathon(HackathonDto d)
    {
        if (d.EndDate < d.StartDate)
            return BadRequest(new { message = "End date must be after start date." });
        var h = new Hackathon
        {
            Title = d.Title,
            Description = d.Description,
            Location = d.Location,
            Category = d.Category,
            StartDate = d.StartDate,
            EndDate = d.EndDate,
            RegistrationDeadline = d.RegistrationDeadline,
            OrganizerId = Me
        };
        db.Hackathons.Add(h);
        await db.SaveChangesAsync();
        return Created($"/api/hackathons/{h.Id}", h);
    }

    [HttpPut("hackathons/{id}"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> UpdateHackathon(int id, HackathonDto d)
    {
        var h = await db.Hackathons.FindAsync(id);
        if (h == null)
            return NotFound();
        if (h.OrganizerId != Me && !User.IsInRole("Administrator"))
            return Forbid();
        h.Title = d.Title;
        h.Description = d.Description;
        h.Location = d.Location;
        h.Category = d.Category;
        h.StartDate = d.StartDate;
        h.EndDate = d.EndDate;
        h.RegistrationDeadline = d.RegistrationDeadline;
        await db.SaveChangesAsync();
        return Ok(h);
    }

    [HttpDelete("hackathons/{id}"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> DeleteHackathon(int id)
    {
        var h = await db.Hackathons.FindAsync(id);
        if (h == null)
            return NotFound();
        if (h.OrganizerId != Me && !User.IsInRole("Administrator"))
            return Forbid();
        h.IsPublished = false;
        await db.SaveChangesAsync();
        return NoContent();
    }

    public record TeamDto(string Name, int HackathonId);
    [HttpGet("hackathons/{id}/teams")]
    public async Task<IActionResult> Teams(int id) => Ok(await db.Teams.Where(t => t.HackathonId == id && t.Hackathon!.IsPublished).Select(t => new { id = t.Id, name = t.Name, hackathonId = t.HackathonId, members = t.Members.Select(m => new { id = m.UserId, name = m.User!.FullName, role = m.Role }) }).ToListAsync());
    [HttpPost("teams"), Authorize]
    public async Task<IActionResult> CreateTeam(TeamDto d)
    {
        if (!await db.Hackathons.AnyAsync(x => x.Id == d.HackathonId && x.RegistrationDeadline >= DateTime.UtcNow))
            return BadRequest(new { message = "Hackathon not found or registration closed." });
        var t = new Team
        {
            Name = d.Name,
            HackathonId = d.HackathonId,
            CreatedById = Me
        };
        t.Members.Add(new TeamMember { UserId = Me, Role = "Leader" });
        db.Teams.Add(t);
        await db.SaveChangesAsync();
        return Ok(new { id = t.Id, name = t.Name });
    }

    public record InviteDto(int UserId);
    [HttpPost("teams/{id}/invite"), Authorize]
    public async Task<IActionResult> Invite(int id, InviteDto d)
    {
        var t = await db.Teams.Include(x => x.Members).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null)
            return NotFound();
        if (!t.Members.Any(x => x.UserId == Me))
            return Forbid();
        if (t.Members.Any(x => x.UserId == d.UserId) || await db.TeamInvitations.AnyAsync(x => x.TeamId == id && x.InvitedUserId == d.UserId && x.Status == "Pending"))
            return Conflict();
        var inv = new TeamInvitation
        {
            TeamId = id,
            InvitedUserId = d.UserId,
            InvitedById = Me
        };
        db.TeamInvitations.Add(inv);
        await db.SaveChangesAsync();
        return Ok(new { inv.Id, inv.TeamId, inv.InvitedUserId, inv.InvitedById, inv.Status, inv.CreatedAt });
    }

    public record InviteByEmailDto([System.ComponentModel.DataAnnotations.EmailAddress] string Email);
    [HttpPost("teams/{id:int}/invite-by-email"), Authorize]
    public async Task<IActionResult> InviteByEmail(int id, InviteByEmailDto input, CancellationToken cancellation)
    {
        var team = await db.Teams.Include(x => x.Hackathon).Include(x => x.Members).SingleOrDefaultAsync(x => x.Id == id && x.Hackathon!.IsPublished, cancellation);
        if (team is null)
            return NotFound();
        if (team.CreatedById != Me)
            return Forbid();
        if (team.Hackathon!.EndDate <= DateTime.UtcNow)
            return Conflict(new { message = "This event has ended." });
        var email = input.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email && x.Role == "Participant", cancellation);
        if (user is null)
            return NotFound(new { message = "No participant account uses that email." });
        if (team.Members.Any(x => x.UserId == user.Id))
            return Conflict(new { message = "This participant is already on your team." });
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellation);
        if (await db.TeamInvitations.AnyAsync(x => x.TeamId == id && x.InvitedUserId == user.Id && x.Status == "Pending", cancellation))
            return Ok(new { message = "That invitation is already pending." });
        db.TeamInvitations.Add(new TeamInvitation { TeamId = id, InvitedUserId = user.Id, InvitedById = Me });
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Ok(new { message = "Invitation sent to the participant’s HackForge inbox." });
    }

    [HttpGet("invitations/me"), Authorize]
    public async Task<IActionResult> MyInvitations() => Ok(await db.TeamInvitations.Include(x => x.Team).Where(x => x.InvitedUserId == Me && x.Status == "Pending").Select(x => new { id = x.Id, teamId = x.TeamId, team = x.Team!.Name, createdAt = x.CreatedAt }).ToListAsync());
    [HttpPost("invitations/{id}/respond"), Authorize]
    public async Task<IActionResult> Respond(int id, [FromQuery] bool accept)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var invitation = await db.TeamInvitations.Include(x => x.Team).ThenInclude(x => x!.Members).SingleOrDefaultAsync(x => x.Id == id && x.InvitedUserId == Me);
        if (invitation is null)
            return NotFound();
        if (invitation.Status != "Pending")
            return Conflict(new { message = "This invitation has already been answered." });
        var team = invitation.Team!;
        if (accept && !team.Members.Any(x => x.UserId == Me))
        {
            var options = await db.EventOptions.FindAsync(team.HackathonId);
            if (options?.TeamSizeLimit is int limit && team.Members.Count >= limit)
                return Conflict(new { message = "This team is full." });
            team.Members.Add(new TeamMember { UserId = Me });
        }

        invitation.Status = accept ? "Accepted" : "Rejected";
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { status = invitation.Status });
    }

    [HttpGet("users/me/teams"), Authorize]
    public async Task<IActionResult> MyTeams() => Ok(await db.TeamMembers.Where(x => x.UserId == Me).Select(x => new { id = x.TeamId, name = x.Team!.Name, hackathonId = x.Team.HackathonId, role = x.Role }).ToListAsync());
    [HttpGet("users/me/matches"), Authorize]
    public async Task<IActionResult> Matches()
    {
        var mine = await db.UserSkills.Where(x => x.UserId == Me).Select(x => x.SkillId).ToListAsync();
        var candidates = await db.Users.Include(x => x.UserSkills).ThenInclude(x => x.Skill).Where(x => x.Id != Me && x.Role == "Participant").ToListAsync();
        return Ok(candidates.Select(u => new { id = u.Id, name = u.FullName, preferredRole = u.PreferredRole, bio = u.Bio, sharedSkills = u.UserSkills.Where(s => mine.Contains(s.SkillId)).Select(s => s.Skill!.Name).ToList(), score = mine.Count == 0 ? 0 : Math.Round(100.0 * u.UserSkills.Count(s => mine.Contains(s.SkillId)) / Math.Max(1, mine.Count), 1) }).OrderByDescending(x => x.score).Take(20));
    }

    public record IdeaDto(string Title, string Description, int HackathonId, int? TeamId);
    [HttpGet("hackathons/{id}/ideas")]
    public async Task<IActionResult> Ideas(int id) => Ok(await db.ProjectIdeas.Where(x => x.HackathonId == id).ToListAsync());
    [HttpPost("ideas"), Authorize]
    public async Task<IActionResult> CreateIdea(IdeaDto d)
    {
        var x = new ProjectIdea
        {
            Title = d.Title,
            Description = d.Description,
            HackathonId = d.HackathonId,
            TeamId = d.TeamId,
            CreatedById = Me
        };
        db.ProjectIdeas.Add(x);
        await db.SaveChangesAsync();
        return Ok(x);
    }

    public record ProjectDto(string Title, string Description, string? RepositoryUrl, string? DemoUrl, int TeamId, string? VideoUrl = null, string? ScreenshotUrl = null);
    [HttpGet("users/me/projects"), Authorize]
    public async Task<IActionResult> MyProjects()
    {
        var userId = Me;
        return Ok(await db.Projects.Where(project => project.Team!.Members.Any(member => member.UserId == userId)).Select(project => new { project.Id, project.TeamId, project.Title, project.Status, project.Description, project.RepositoryUrl, project.DemoUrl, project.VideoUrl, project.ScreenshotUrl }).ToListAsync());
    }

    public record EditProjectInput([System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MaxLength(160)] string Title, [System.ComponentModel.DataAnnotations.MaxLength(2500)] string? Description, [System.ComponentModel.DataAnnotations.MaxLength(500)] string? RepositoryUrl, [System.ComponentModel.DataAnnotations.MaxLength(500)] string? DemoUrl, [System.ComponentModel.DataAnnotations.MaxLength(500)] string? VideoUrl = null, [System.ComponentModel.DataAnnotations.MaxLength(500)] string? ScreenshotUrl = null);
    [HttpPut("projects/{id:int}"), Authorize]
    public async Task<IActionResult> EditProject(int id, EditProjectInput input, CancellationToken cancellation)
    {
        var project = await db.Projects.Include(x => x.Team).ThenInclude(x => x!.Members).SingleOrDefaultAsync(x => x.Id == id, cancellation);
        if (project is null)
            return NotFound();
        if (!project.Team!.Members.Any(x => x.UserId == Me))
            return Forbid();
        if ((!string.IsNullOrWhiteSpace(input.RepositoryUrl) && !IsWebUrl(input.RepositoryUrl)) || (!string.IsNullOrWhiteSpace(input.DemoUrl) && !IsWebUrl(input.DemoUrl)))
            return BadRequest(new { message = "Repository and demo links must use HTTP or HTTPS." });
        if (!IsOptionalHttpsLink(input.VideoUrl) || !IsOptionalHttpsLink(input.ScreenshotUrl))
            return BadRequest(new { message = "Video and screenshot links must use HTTPS." });
        var options = await db.EventOptions.FindAsync([project.Team.HackathonId], cancellation);
        if (options?.SubmissionDeadline is DateTime deadline && deadline < DateTime.UtcNow && !options.AllowLateSubmissions)
            return Conflict(new { message = "The submission deadline has passed." });
        if (await db.Judgings.AnyAsync(x => x.ProjectId == id, cancellation))
            return Conflict(new { message = "Projects are locked after judging begins." });
        project.Title = input.Title.Trim();
        project.Description = input.Description?.Trim() ?? "";
        project.RepositoryUrl = input.RepositoryUrl?.Trim() ?? "";
        project.DemoUrl = input.DemoUrl?.Trim() ?? "";
        if (input.VideoUrl is not null)
            project.VideoUrl = input.VideoUrl.Trim();
        if (input.ScreenshotUrl is not null)
            project.ScreenshotUrl = input.ScreenshotUrl.Trim();
        await db.SaveChangesAsync(cancellation);
        return NoContent();
    }

    private static bool IsOptionalHttpsLink(string? value) => string.IsNullOrWhiteSpace(value) || (value.Length <= 500 && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.UserInfo.Length == 0);
    private static bool IsWebUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
    [HttpGet("hackathons/{id}/projects")]
    public async Task<IActionResult> Projects(int id) => Ok(await db.Projects.Include(x => x.Team).Where(x => x.Team!.HackathonId == id && x.Team.Hackathon!.IsPublished && x.Status == "Submitted").Select(x => new { id = x.Id, title = x.Title, description = x.Description, repositoryUrl = x.RepositoryUrl, demoUrl = x.DemoUrl, videoUrl = x.VideoUrl, screenshotUrl = x.ScreenshotUrl, status = x.Status, teamId = x.TeamId, team = x.Team!.Name }).ToListAsync());
    [HttpPost("projects"), Authorize]
    public async Task<IActionResult> CreateProject(ProjectDto d)
    {
        if (!IsOptionalHttpsLink(d.VideoUrl) || !IsOptionalHttpsLink(d.ScreenshotUrl) || string.IsNullOrWhiteSpace(d.Title) || d.Title.Length > 160 || d.Description.Length > 2500 || d.RepositoryUrl?.Length > 500 || d.DemoUrl?.Length > 500 || (!string.IsNullOrWhiteSpace(d.RepositoryUrl) && !IsWebUrl(d.RepositoryUrl)) || (!string.IsNullOrWhiteSpace(d.DemoUrl) && !IsWebUrl(d.DemoUrl)))
            return BadRequest(new { message = "Enter valid project details and HTTP or HTTPS links." });
        var team = await db.Teams.Include(x => x.Members).FirstOrDefaultAsync(x => x.Id == d.TeamId);
        if (team == null)
            return NotFound();
        if (!team.Members.Any(x => x.UserId == Me))
            return Forbid();
        if (await db.Projects.AnyAsync(x => x.TeamId == d.TeamId))
            return Conflict(new { message = "A project already exists for this team." });
        var p = new Project
        {
            Title = d.Title,
            Description = d.Description,
            RepositoryUrl = d.RepositoryUrl ?? "",
            DemoUrl = d.DemoUrl ?? "",
            VideoUrl = d.VideoUrl?.Trim() ?? "",
            ScreenshotUrl = d.ScreenshotUrl?.Trim() ?? "",
            TeamId = d.TeamId
        };
        db.Projects.Add(p);
        await db.SaveChangesAsync();
        return Ok(new { p.Id, p.Title, p.Description, p.RepositoryUrl, p.DemoUrl, p.VideoUrl, p.ScreenshotUrl, p.TeamId, p.SubmittedAt, p.Status });
    }

    [HttpPost("projects/{id}/submit"), Authorize]
    public async Task<IActionResult> Submit(int id)
    {
        var p = await db.Projects.Include(x => x.Team).ThenInclude(x => x!.Members).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return NotFound();
        if (!p.Team!.Members.Any(x => x.UserId == Me))
            return Forbid();
        if (p.Status == "Submitted")
            return Ok(new { message = "Project submitted.", submittedAt = p.SubmittedAt is { } submitted ? DateTime.SpecifyKind(submitted, DateTimeKind.Utc) : (DateTime? )null });
        var options = await db.EventOptions.FindAsync(p.Team!.HackathonId);
        if (options?.SubmissionDeadline is DateTime deadline && deadline < DateTime.UtcNow && !options.AllowLateSubmissions)
            return Conflict(new { message = "The submission deadline has passed." });
        p.Status = "Submitted";
        p.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { message = "Project submitted.", submittedAt = p.SubmittedAt });
    }

    public record CriteriaDto(string Name, int MaxScore, decimal Weight);
    [HttpPost("hackathons/{id}/criteria"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> AddCriteria(int id, CriteriaDto d)
    {
        if (!await CanManageEvent(id))
            return Forbid();
        var name = d.Name.Trim();
        if (name.Length is < 1 or > 100 || d.MaxScore is < 1 or > 100 || d.Weight <= 0 || d.Weight > 1)
            return BadRequest(new { message = "Enter a criterion name, maximum from 1 to 100, and weight from 0 to 100 percent." });
        if (await db.Criteria.AnyAsync(x => x.HackathonId == id && x.Name == name))
            return Conflict(new { message = "A criterion with that name already exists." });
        if (await db.Judgings.AnyAsync(review => db.Projects.Any(project => project.Id == review.ProjectId && project.Team!.HackathonId == id)))
            return Conflict(new { message = "The rubric is locked once judging begins." });
        var weights = await db.Criteria.Where(x => x.HackathonId == id).Select(x => x.Weight).ToListAsync();
        if (weights.Sum() + d.Weight > 1)
            return BadRequest(new { message = "The rubric weights cannot exceed 100 percent." });
        var c = new Criteria
        {
            HackathonId = id,
            Name = name,
            MaxScore = d.MaxScore,
            Weight = d.Weight
        };
        db.Criteria.Add(c);
        await db.SaveChangesAsync();
        return Ok(c);
    }

    [HttpGet("hackathons/{id}/criteria")]
    public async Task<IActionResult> GetCriteria(int id) => Ok(await db.Criteria.Where(x => x.HackathonId == id).ToListAsync());
    public record JudgeAssignDto(int? UserId, [System.ComponentModel.DataAnnotations.EmailAddress] string? Email);
    [HttpPost("hackathons/{id}/judges"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> AssignJudge(int id, JudgeAssignDto d)
    {
        if (!await db.Hackathons.AnyAsync(x => x.Id == id && x.IsPublished && (x.OrganizerId == Me || User.IsInRole("Administrator"))))
            return Forbid();
        var email = d.Email?.Trim().ToLowerInvariant();
        var user = d.UserId.HasValue ? await db.Users.FindAsync(d.UserId.Value) : await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        if (user == null)
            return NotFound(new { message = "No HackForge account matches that judge." });
        if (user.Role is not ("Participant" or "Judge"))
            return Conflict(new { message = "Assign a participant or an existing judge." });
        if (!await db.Judges.AnyAsync(x => x.HackathonId == id && x.UserId == user.Id))
            db.Judges.Add(new Judge { HackathonId = id, UserId = user.Id });
        user.Role = "Judge";
        await db.SaveChangesAsync();
        return Ok(new { message = "Judge assigned. The user role is now Judge." });
    }

    public record JudgingDto(string Feedback, Dictionary<int, decimal> Scores);
    [HttpPost("projects/{id}/judgings"), Authorize(Roles = "Judge,Administrator")]
    public async Task<IActionResult> JudgeProject(int id, JudgingDto d)
    {
        var p = await db.Projects.Include(x => x.Team).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return NotFound();
        if (await db.TeamMembers.AnyAsync(x => x.TeamId == p.TeamId && x.UserId == Me))
            return Forbid();
        var j = await db.Judges.FirstOrDefaultAsync(x => x.UserId == Me && x.HackathonId == p.Team!.HackathonId);
        if (j == null && !User.IsInRole("Administrator"))
            return Forbid();
        var criteria = await db.Criteria.Where(x => x.HackathonId == p.Team!.HackathonId).ToListAsync();
        if (criteria.Count == 0 || criteria.Any(c => !d.Scores.ContainsKey(c.Id) || d.Scores[c.Id] < 0 || d.Scores[c.Id] > c.MaxScore))
            return BadRequest(new { message = "Provide a valid score for every criterion." });
        var record = new Judging
        {
            ProjectId = id,
            JudgeId = j?.Id ?? 0,
            Feedback = d.Feedback
        };
        foreach (var c in criteria)
            record.Scores.Add(new Score { CriteriaId = c.Id, Value = d.Scores[c.Id] });
        db.Judgings.Add(record);
        await db.SaveChangesAsync();
        return Ok(new { message = "Evaluation saved." });
    }

    [HttpGet("hackathons/{id}/leaderboard")]
    public async Task<IActionResult> Leaderboard(int id, CancellationToken cancellation)
    {
        if (!await db.Hackathons.AnyAsync(x => x.Id == id && x.IsPublished, cancellation))
            return NotFound();
        var projects = await db.Projects.AsNoTracking().Include(x => x.Team).ThenInclude(x => x!.Members).Where(x => x.Team!.HackathonId == id && x.Status == "Submitted").ToListAsync(cancellation);
        var rubric = await db.Criteria.AsNoTracking().Where(x => x.HackathonId == id && x.MaxScore > 0 && x.Weight > 0).ToListAsync(cancellation);
        var assignments = await db.Judges.Where(x => x.HackathonId == id).ToDictionaryAsync(x => x.Id, x => x.UserId, cancellation);
        var reviews = await db.Judgings.AsNoTracking().Include(x => x.Scores).Where(x => db.Projects.Any(p => p.Id == x.ProjectId && p.Team!.HackathonId == id && p.Status == "Submitted")).ToListAsync(cancellation);
        var reviewsByProject = reviews.ToLookup(x => x.ProjectId);
        var results = projects.Select(project =>
        {
            var memberIds = project.Team!.Members.Select(x => x.UserId).ToHashSet();
            var judgeScores = reviewsByProject[project.Id].Where(x => assignments.TryGetValue(x.JudgeId, out var userId) && !memberIds.Contains(userId)).GroupBy(x => assignments[x.JudgeId]).Select(x => x.MaxBy(review => review.Id)!).Select(x => RubricScore.Percentage(rubric, x.Scores.ToDictionary(score => score.CriteriaId, score => score.Value))).OfType<decimal>().ToArray();
            return new
            {
                id = project.Id,
                project = project.Title,
                teamId = project.TeamId,
                team = project.Team.Name,
                members = memberIds,
                score = judgeScores.Length == 0 ? 0m : Math.Round(judgeScores.Average(), 2),
                judges = judgeScores.Length
            };
        }).OrderByDescending(x => x.judges > 0).ThenByDescending(x => x.score).ThenBy(x => x.id);
        return Ok(results);
    }

    public record AnnouncementDto(string Title, string Content);
    [HttpGet("hackathons/{id}/announcements")]
    public async Task<IActionResult> Announcements(int id) => Ok(await db.Announcements.Where(x => x.HackathonId == id).OrderByDescending(x => x.CreatedAt).ToListAsync());
    [HttpPost("hackathons/{id}/announcements"), Authorize(Roles = "Organizer,Administrator")]
    public async Task<IActionResult> AddAnnouncement(int id, AnnouncementDto d)
    {
        if (!await CanManageEvent(id))
            return Forbid();
        var a = new Announcement
        {
            HackathonId = id,
            AuthorId = Me,
            Title = d.Title,
            Content = d.Content
        };
        db.Announcements.Add(a);
        await db.SaveChangesAsync();
        return Ok(a);
    }

    private Task<bool> CanManageEvent(int id)
    {
        var userId = Me;
        var administrator = User.IsInRole("Administrator");
        return db.Hackathons.AnyAsync(x => x.Id == id && x.IsPublished && (administrator || x.OrganizerId == userId || db.CoOrganizers.Any(co => co.HackathonId == x.Id && co.UserId == userId)));
    }

    [HttpGet("dashboard"), Authorize]
    public async Task<IActionResult> Dashboard()
    {
        var userTeams = await db.TeamMembers.CountAsync(x => x.UserId == Me);
        return Ok(new { hackathons = await db.Hackathons.CountAsync(x => x.IsPublished), teams = await db.Teams.CountAsync(), myTeams = userTeams, projects = await db.Projects.CountAsync(), pendingInvitations = await db.TeamInvitations.CountAsync(x => x.InvitedUserId == Me && x.Status == "Pending") });
    }
}
