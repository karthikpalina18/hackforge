using System.Security.Cryptography;
using HackForge.Models;
using HackForge.Services;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Data;

internal static class DemoTournament
{
    private const string OrganizerEmail = "showcase-organizer@hackforge.test";

    public static async Task Seed(HackForgeDbContext db, AuthService auth, string password)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Users.AnyAsync(user => user.Email == OrganizerEmail)) return;

        AppUser Account(string name, string email, string role)
        {
            var user = new AppUser { FullName = name, Email = email, Role = role };
            user.PasswordHash = auth.Hash(user, password);
            return user;
        }

        var start = DateTime.UtcNow.Date.AddDays(-7).AddHours(9);
        var hackathon = new Hackathon
        {
            Title = "Civic Tech Showcase",
            Description = "Ten teams built tools for neighborhoods, public services and community organizations.",
            Location = "Paris, France",
            Category = "Civic Tech",
            StartDate = start,
            EndDate = start.AddDays(1).AddHours(8),
            RegistrationDeadline = start.AddDays(-1),
            Organizer = Account("Morgan Ellis", OrganizerEmail, "Organizer")
        };
        var judges = new[]
        {
            Account("Riley Quinn", "showcase-judge1@hackforge.test", "Judge"),
            Account("Nadia Brooks", "showcase-judge2@hackforge.test", "Judge")
        };
        string[] skillNames =
        [
            "Accessibility", "API Design", "Data Analysis", "Data Visualization", "Frontend Development",
            "Geospatial Mapping", "Machine Learning", "Mobile Development", "Product Design",
            "Prototyping", "SQL", "User Research"
        ];
        var skillsByName = (await db.Skills.Where(skill => skillNames.Contains(skill.Name)).ToListAsync())
            .ToDictionary(skill => skill.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var name in skillNames)
        {
            if (skillsByName.ContainsKey(name)) continue;
            var skill = new Skill { Name = name };
            skillsByName.Add(name, skill);
            db.Skills.Add(skill);
        }

        db.AddRange(judges);
        db.Hackathons.Add(hackathon);
        await db.SaveChangesAsync();

        var criteria = new[]
        {
            new Criteria { HackathonId = hackathon.Id, Name = "Community impact", MaxScore = 10, Weight = 0.4m },
            new Criteria { HackathonId = hackathon.Id, Name = "Technical execution", MaxScore = 10, Weight = 0.35m },
            new Criteria { HackathonId = hackathon.Id, Name = "Usability", MaxScore = 10, Weight = 0.25m }
        };
        var assignments = judges.Select(user => new Judge { HackathonId = hackathon.Id, UserId = user.Id }).ToArray();
        db.AddRange(criteria);
        db.AddRange(assignments);

        (string Team, string Project, string Description)[] entries =
        [
            ("Signal Studio", "Safe Steps", "Maps well-lit walking routes and reports broken streetlights."),
            ("Civic Circuit", "Permit Plain", "Turns public permit requirements into readable checklists."),
            ("Map Makers", "Shade Finder", "Helps residents find shaded paths and public water fountains."),
            ("Open Pantry", "Pantry Link", "Shows where and when community pantries have supplies."),
            ("Bus Bench", "Stop Notes", "Collects riders' accessibility notes about bus stops."),
            ("Repair Relay", "Fix It Together", "Matches broken household items with local repair workshops."),
            ("Queue Crew", "Wait Watch", "Displays estimated wait times for council service desks."),
            ("Quiet Blocks", "Calm Streets", "Helps users find quieter places to study and work."),
            ("Garden Grid", "Plot Share", "Coordinates volunteer shifts and harvests for shared gardens."),
            ("Access Allies", "Venue Lens", "Publishes accessibility details for public event venues.")
        ];
        var firstNames = new[] { "Avery", "Bailey", "Casey", "Drew", "Emery", "Finley", "Harper", "Jamie", "Kai", "Logan" };
        var lastNames = new[] { "Reed", "Patel", "Nguyen", "Silva" };
        var random = new Random(74103);
        var projects = new List<Project>();
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            var shuffled = skillNames.Select(name => skillsByName[name]).ToArray();
            random.Shuffle(shuffled.AsSpan());
            var teamSkills = shuffled.Take(4).ToArray();
            var members = new AppUser[4];
            for (var slot = 0; slot < members.Length; slot++)
            {
                var user = Account($"{firstNames[index]} {lastNames[slot]}",
                    $"showcase-team{index + 1:00}-member{slot + 1}@hackforge.test", "Participant");
                user.PreferredRole = teamSkills[slot].Name;
                foreach (var skill in teamSkills)
                    user.UserSkills.Add(new UserSkill { Skill = skill, Level = random.Next(2, 6) });

                members[slot] = user;
                db.Registrations.Add(new Registration
                {
                    Hackathon = hackathon, User = user,
                    Code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
                    RegisteredAt = start.AddDays(-2), CheckedInAt = start.AddMinutes(random.Next(1, 36))
                });
            }

            var team = new Team { Name = entry.Team, Hackathon = hackathon, CreatedBy = members[0], CreatedAt = start };
            for (var slot = 0; slot < members.Length; slot++)
                team.Members.Add(new TeamMember { User = members[slot], Role = slot == 0 ? "Leader" : "Member", JoinedAt = start });

            projects.Add(new Project
            {
                Title = entry.Project, Description = entry.Description, Team = team,
                Status = "Submitted", SubmittedAt = hackathon.EndDate.AddMinutes(-random.Next(10, 91))
            });
        }
        db.Projects.AddRange(projects);
        await db.SaveChangesAsync();

        foreach (var project in projects)
        {
            foreach (var judge in assignments)
            {
                var review = new Judging
                {
                    ProjectId = project.Id, JudgeId = judge.Id, CreatedAt = hackathon.EndDate,
                    Feedback = "Reviewed the submitted demo for community impact, implementation and usability."
                };
                foreach (var criterion in criteria)
                    review.Scores.Add(new Score { CriteriaId = criterion.Id, Value = random.Next(55, 101) / 10m });

                db.Judgings.Add(review);
            }
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
