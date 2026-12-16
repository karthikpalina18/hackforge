using HackForge.Models;
using Microsoft.EntityFrameworkCore;

namespace HackForge.Data;
public class HackForgeDbContext(DbContextOptions<HackForgeDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<UserSkill> UserSkills => Set<UserSkill>();
    public DbSet<Hackathon> Hackathons => Set<Hackathon>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<TeamInvitation> TeamInvitations => Set<TeamInvitation>();
    public DbSet<ProjectIdea> ProjectIdeas => Set<ProjectIdea>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Judge> Judges => Set<Judge>();
    public DbSet<Criteria> Criteria => Set<Criteria>();
    public DbSet<Judging> Judgings => Set<Judging>();
    public DbSet<Score> Scores => Set<Score>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<CheckInVolunteer> CheckInVolunteers => Set<CheckInVolunteer>();
    public DbSet<GoogleIdentity> GoogleIdentities => Set<GoogleIdentity>();
    public DbSet<EventOptions> EventOptions => Set<EventOptions>();
    public DbSet<EventWaitlistEntry> EventWaitlist => Set<EventWaitlistEntry>();
    public DbSet<ProfileLinks> ProfileLinks => Set<ProfileLinks>();
    public DbSet<TeamPost> TeamPosts => Set<TeamPost>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<CoOrganizer> CoOrganizers => Set<CoOrganizer>();
    public DbSet<SponsorPrize> SponsorPrizes => Set<SponsorPrize>();
    public DbSet<RegistrationPolicy> RegistrationPolicies => Set<RegistrationPolicy>();
    public DbSet<RegistrationApplication> RegistrationApplications => Set<RegistrationApplication>();
    public DbSet<EventQuestion> EventQuestions => Set<EventQuestion>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<RegistrationPolicy>().HasKey(x => x.HackathonId);
        b.Entity<RegistrationPolicy>().HasOne<Hackathon>().WithOne().HasForeignKey<RegistrationPolicy>(x => x.HackathonId);
        b.Entity<RegistrationApplication>().HasKey(x => new { x.HackathonId, x.UserId });
        b.Entity<RegistrationApplication>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<RegistrationApplication>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<SponsorPrize>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<SponsorPrize>().HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<EventQuestion>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<EventQuestion>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<EventQuestion>().HasIndex(x => new { x.HackathonId, x.Id });
        b.Entity<CoOrganizer>().HasKey(x => new { x.HackathonId, x.UserId });
        b.Entity<CoOrganizer>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<CoOrganizer>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TeamPost>().HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId);
        b.Entity<TeamPost>().HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TeamPost>().HasIndex(x => new { x.TeamId, x.Id });
        b.Entity<AppUser>().Property(x => x.EventAnnouncementsEnabled).HasDefaultValue(true);
        b.Entity<ProfileLinks>().HasKey(x => x.UserId);
        b.Entity<ProfileLinks>().HasOne<AppUser>().WithOne().HasForeignKey<ProfileLinks>(x => x.UserId);
        b.Entity<EventOptions>().HasKey(x => x.HackathonId);
        b.Entity<EventOptions>().HasOne<Hackathon>().WithOne().HasForeignKey<EventOptions>(x => x.HackathonId);
        b.Entity<EventWaitlistEntry>().HasKey(x => new { x.HackathonId, x.UserId });
        b.Entity<EventWaitlistEntry>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<EventWaitlistEntry>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<GoogleIdentity>().HasKey(x => x.Subject);
        b.Entity<GoogleIdentity>().Property(x => x.Subject).HasMaxLength(255).IsUnicode(false);
        b.Entity<GoogleIdentity>().Property(x => x.Provider).HasMaxLength(10).HasDefaultValue("google");
        b.Entity<GoogleIdentity>().HasIndex(x => new { x.UserId, x.Provider }).IsUnique();
        b.Entity<GoogleIdentity>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
        b.Entity<CheckInVolunteer>().HasKey(x => new { x.HackathonId, x.UserId });
        b.Entity<CheckInVolunteer>().HasOne<Hackathon>().WithMany().HasForeignKey(x => x.HackathonId);
        b.Entity<CheckInVolunteer>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Registration>().HasKey(x => new { x.HackathonId, x.UserId });
        b.Entity<Registration>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Registration>().HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Skill>().HasIndex(x => x.Name).IsUnique();
        b.Entity<UserSkill>().HasIndex(x => new { x.UserId, x.SkillId }).IsUnique();
        b.Entity<TeamMember>().HasIndex(x => new { x.TeamId, x.UserId }).IsUnique();
        b.Entity<UserSkill>().HasOne(x => x.User).WithMany(x => x.UserSkills).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<UserSkill>().HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TeamMember>().HasOne(x => x.Team).WithMany(x => x.Members).HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TeamMember>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Team>().HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.Entity<TeamInvitation>().HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TeamInvitation>().HasOne(x => x.InvitedUser).WithMany().HasForeignKey(x => x.InvitedUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Project>().HasIndex(x => x.TeamId).IsUnique();
        b.Entity<Score>().HasIndex(x => new { x.JudgingId, x.CriteriaId }).IsUnique();
        b.Entity<Criteria>().Property(x => x.Weight).HasPrecision(18, 4);
        b.Entity<Score>().Property(x => x.Value).HasPrecision(18, 4);
    }
}
