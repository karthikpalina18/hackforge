using HackForge.Models;
using HackForge.Services;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Data;

internal static class DemoData
{
    public static async Task Seed(HackForgeDbContext db, AuthService auth, string password)
    {
        if (password.Length < 8) throw new InvalidOperationException("Demo:Password must be at least eight characters.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Users.AnyAsync(x => x.Email == "organizer@hackforge.test")) return;

        AppUser Account(string name, string email, string role, string preferredRole = "")
        {
            var user = new AppUser { FullName = name, Email = email + "@hackforge.test", Role = role, PreferredRole = preferredRole };
            user.PasswordHash = auth.Hash(user, password);
            return user;
        }

        var organizer = Account("Camille Martin", "organizer", "Organizer");
        var participant = Account("Alex Chen", "participant", "Participant", "Backend developer");
        var designer = Account("Sam Rivera", "designer", "Participant", "Product designer");
        var judge = Account("Jordan Bell", "judge", "Judge");
        var skill = new Skill { Name = "Prototyping" };
        participant.UserSkills.Add(new UserSkill { Skill = skill, Level = 4 });
        designer.UserSkills.Add(new UserSkill { Skill = skill, Level = 5 });
        db.Users.AddRange(organizer, participant, designer, judge);

        var today = DateTime.UtcNow.Date;
        Hackathon Event(string title, string description, string location, string category, int offset) => new()
        {
            Title = title, Description = description, Location = location, Category = category,
            StartDate = today.AddDays(offset).AddHours(9),
            EndDate = today.AddDays(offset + 2).AddHours(17),
            RegistrationDeadline = today.AddDays(offset - 2).AddHours(18),
            Organizer = organizer
        };
        var climate = Event("Climate Build Weekend", "Prototype tools that help neighborhoods adapt to heat and flooding.", "Paris, France", "Climate", 14);
        var accessibility = Event("Accessible by Design", "Build and test more accessible everyday digital services.", "Online", "Accessibility", 28);
        var mobility = Event("City Mobility Sprint", "Explore practical ways to make local travel safer and easier.", "Lyon, France", "Mobility", -14);
        db.Hackathons.AddRange(climate, accessibility, mobility);
        await db.SaveChangesAsync();

        var team = new Team { Name = "Street Signals", Hackathon = mobility, CreatedBy = designer };
        team.Members.Add(new TeamMember { User = designer, Role = "Leader" });
        var project = new Project
        {
            Title = "Crosswalk Kit",
            Description = "A toolkit for mapping accessibility barriers near pedestrian crossings.",
            Team = team, Status = "Submitted", SubmittedAt = mobility.EndDate
        };
        var assignment = new Judge { HackathonId = mobility.Id, UserId = judge.Id };
        var criterion = new Criteria { HackathonId = mobility.Id, Name = "Community impact", Weight = 1, MaxScore = 10 };
        db.AddRange(project, assignment, criterion);
        db.Announcements.Add(new Announcement
        {
            HackathonId = climate.Id, AuthorId = organizer.Id, Title = "Check-in opens at 8:30",
            Content = "Bring your HackForge pass and show the QR code when you arrive."
        });
        await db.SaveChangesAsync();
        db.TeamInvitations.Add(new TeamInvitation { TeamId = team.Id, InvitedById = designer.Id, InvitedUserId = participant.Id });
        var judging = new Judging { ProjectId = project.Id, JudgeId = assignment.Id, Feedback = "Clear field testing and actionable findings." };
        judging.Scores.Add(new Score { CriteriaId = criterion.Id, Value = 9 });
        db.Judgings.Add(judging);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
