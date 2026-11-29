using Microsoft.AspNetCore.DataProtection;
using System.Security.Claims;
using System.Threading.RateLimiting;
using System.Text;
using HackForge.Data;
using HackForge.Models;
using HackForge.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var configuration = builder.Configuration;
var demo = builder.Environment.IsDevelopment() && configuration.GetValue<bool>("Demo:Enabled");

if (demo)
{
    var demoFile = Path.GetFullPath(configuration["Demo:Database"] ?? "App_Data/hackforge-demo.db");
    Directory.CreateDirectory(Path.GetDirectoryName(demoFile)!);
    var sqlite = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = demoFile };
    builder.Services.AddDbContext<HackForgeDbContext>(options => options.UseSqlite(sqlite.ConnectionString));
    builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
    configuration["Jwt:Issuer"] = "HackForge.Demo";
    configuration["Jwt:Audience"] = "HackForge.Demo";
    configuration["Mail:Mode"] = "Pickup";
}
else
{
    var connectionString = configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");
    builder.Services.AddDbContext<HackForgeDbContext>(options => options.UseSqlServer(connectionString));
}

builder.Services.AddHttpClient<GmailTicketSender>();
builder.Services.AddScoped<PassMail>();
builder.Services.AddScoped<AccountLinks>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("account-access", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    options.AddPolicy("google-finish", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    options.AddPolicy("pass-mail", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 3,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        }));
});
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<PasswordHasher<AppUser>>();

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("JWT key 'Jwt:Key' was not found.");
var authentication = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var db = context.HttpContext.RequestServices.GetRequiredService<HackForgeDbContext>();
                if (!int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
                {
                    context.Fail("Invalid account.");
                    return;
                }
                var version = await db.Users.Where(x => x.Id == id).Select(x => (int?)x.SessionVersion)
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                if (version is null || (principal!.FindFirstValue("hf_session") ?? "0") != version.Value.ToString())
                    context.Fail("Session expired.");
            }
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

authentication.AddGoogleSignIn(configuration);
authentication.AddGitHubSignIn(configuration);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

var publicDomain = configuration["RAILWAY_PUBLIC_DOMAIN"];
if (!string.IsNullOrWhiteSpace(publicDomain))
{
    app.Use(async (context, next) =>
    {
        if (string.Equals(context.Request.Host.Host, publicDomain, StringComparison.OrdinalIgnoreCase) &&
            context.Request.Headers["X-Forwarded-Proto"] == "https")
            context.Request.Scheme = "https";
        await next(context);
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HackForgeDbContext>();
    if (demo)
    {
        await db.Database.EnsureCreatedAsync();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM pragma_table_info('Users')";
            var columns = new HashSet<string>();
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync()) columns.Add(reader.GetString(0));
            if (!columns.Contains("EventAnnouncementsEnabled"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN EventAnnouncementsEnabled INTEGER NOT NULL DEFAULT 1");
            if (!columns.Contains("EmailVerifiedAt"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN EmailVerifiedAt TEXT");
            using var projectCommand = connection.CreateCommand();
            projectCommand.CommandText = "SELECT name FROM pragma_table_info('Projects')";
            var projectColumns = new HashSet<string>();
            await using (var reader = await projectCommand.ExecuteReaderAsync())
                while (await reader.ReadAsync()) projectColumns.Add(reader.GetString(0));
            if (!projectColumns.Contains("VideoUrl"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Projects ADD COLUMN VideoUrl TEXT NOT NULL DEFAULT ''");
            if (!projectColumns.Contains("ScreenshotUrl"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Projects ADD COLUMN ScreenshotUrl TEXT NOT NULL DEFAULT ''");
            if (!columns.Contains("SessionVersion"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN SessionVersion INTEGER NOT NULL DEFAULT 0");
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        // EnsureCreated leaves existing demo databases at their original schema.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS EventQuestions (
                Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                AuthorId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                Question TEXT NOT NULL, Answer TEXT NOT NULL, CreatedAt TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_EventQuestions_AuthorId ON EventQuestions(AuthorId);
            CREATE INDEX IF NOT EXISTS IX_EventQuestions_HackathonId_Id ON EventQuestions(HackathonId, Id);
            CREATE TABLE IF NOT EXISTS RegistrationPolicies (
                HackathonId INTEGER NOT NULL PRIMARY KEY REFERENCES Hackathons(Id) ON DELETE CASCADE,
                Questions TEXT NOT NULL, RequiresApproval INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS RegistrationApplications (
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                UserId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                Answers TEXT NOT NULL, Status TEXT NOT NULL, CreatedAt TEXT NOT NULL,
                PRIMARY KEY (HackathonId, UserId)
            );
            CREATE INDEX IF NOT EXISTS IX_RegistrationApplications_UserId ON RegistrationApplications(UserId);
            CREATE TABLE IF NOT EXISTS SponsorPrizes (
                Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                ProjectId INTEGER REFERENCES Projects(Id) ON DELETE RESTRICT,
                Name TEXT NOT NULL, Sponsor TEXT NOT NULL, Challenge TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_SponsorPrizes_HackathonId ON SponsorPrizes(HackathonId);
            CREATE INDEX IF NOT EXISTS IX_SponsorPrizes_ProjectId ON SponsorPrizes(ProjectId);
            CREATE TABLE IF NOT EXISTS CoOrganizers (
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                UserId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                PRIMARY KEY (HackathonId, UserId)
            );
            CREATE INDEX IF NOT EXISTS IX_CoOrganizers_UserId ON CoOrganizers(UserId);
            CREATE TABLE IF NOT EXISTS AuditEntries (
                Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                ActorId INTEGER NOT NULL, Action TEXT NOT NULL, Route TEXT NOT NULL,
                StatusCode INTEGER NOT NULL, OccurredAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS TeamPosts (
                Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                TeamId INTEGER NOT NULL REFERENCES Teams(Id) ON DELETE CASCADE,
                AuthorId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                Body TEXT NOT NULL, ResourceUrl TEXT NOT NULL, CreatedAt TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_TeamPosts_TeamId_Id ON TeamPosts(TeamId, Id);
            CREATE INDEX IF NOT EXISTS IX_TeamPosts_AuthorId ON TeamPosts(AuthorId);
            CREATE TABLE IF NOT EXISTS ProfileLinks (
                UserId INTEGER NOT NULL PRIMARY KEY REFERENCES Users(Id) ON DELETE CASCADE,
                GitHubUrl TEXT NOT NULL, LinkedInUrl TEXT NOT NULL, AvatarUrl TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS EventOptions (
                HackathonId INTEGER NOT NULL PRIMARY KEY REFERENCES Hackathons(Id) ON DELETE CASCADE,
                Mode TEXT NOT NULL, Tracks TEXT NOT NULL, Schedule TEXT NOT NULL, Rules TEXT NOT NULL,
                Prizes TEXT NOT NULL, Faq TEXT NOT NULL, Sponsors TEXT NOT NULL,
                RegistrationCapacity INTEGER, TeamSizeLimit INTEGER,
                SubmissionDeadline TEXT, AllowLateSubmissions INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS EventWaitlist (
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                UserId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                JoinedAt TEXT NOT NULL, PRIMARY KEY (HackathonId, UserId)
            );
            CREATE INDEX IF NOT EXISTS IX_EventWaitlist_UserId ON EventWaitlist(UserId);
            CREATE TABLE IF NOT EXISTS GoogleIdentities (
                Subject TEXT NOT NULL PRIMARY KEY, Provider TEXT NOT NULL DEFAULT 'google',
                UserId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS CheckInVolunteers (
                HackathonId INTEGER NOT NULL REFERENCES Hackathons(Id) ON DELETE CASCADE,
                UserId INTEGER NOT NULL REFERENCES Users(Id) ON DELETE RESTRICT,
                PRIMARY KEY (HackathonId, UserId)
            );
            CREATE INDEX IF NOT EXISTS IX_CheckInVolunteers_UserId ON CheckInVolunteers(UserId);
            """);
        var identityColumns = new HashSet<string>();
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT name FROM pragma_table_info('GoogleIdentities')";
            await using (var reader = await command.ExecuteReaderAsync())
                while (await reader.ReadAsync()) identityColumns.Add(reader.GetString(0));
            if (!identityColumns.Contains("Provider"))
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE GoogleIdentities ADD COLUMN Provider TEXT NOT NULL DEFAULT 'google'");
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_GoogleIdentities_UserId_Provider ON GoogleIdentities(UserId,Provider)");
            await db.Database.ExecuteSqlRawAsync("DROP INDEX IF EXISTS IX_GoogleIdentities_UserId");
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        var auth = scope.ServiceProvider.GetRequiredService<AuthService>();
        var password = configuration["Demo:Password"]
            ?? throw new InvalidOperationException("Set Demo:Password for the demo accounts.");
        await DemoData.Seed(db, auth, password);
        await DemoTournament.Seed(db, auth, password);
    }
    else
    {
        await db.Database.MigrateAsync();
    }
}

app.UseExceptionHandler(error => error.Run(context => Results.Problem().ExecuteAsync(context)));
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<OperationsMiddleware>();

app.MapControllers();

app.Run();
