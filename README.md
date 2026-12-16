# HackForge

HackForge is a web application for running hackathons from event setup through registration, team formation, judging, and certificates. Participants use the main website. Organizers, judges, and check-in volunteers use the staff workspace.

[Live application](https://hackforge-production-941d1819.up.railway.app/) · [GitHub repository](https://github.com/karthikpalina18/hackforge)

## How HackForge works

**At startup**, `Program.cs` registers the controllers and services, connects Entity Framework Core to the database, and starts serving the website.

**During a request**, the browser calls an API endpoint. The controller receives the request first. It checks permissions and event rules, calls a service if it needs one, and reads or writes data through `HackForgeDbContext`. The response goes back to the browser.

```mermaid
flowchart LR
    B["Website in the browser"] -->|"HTTP request"| C["Controller"]
    C -->|"Reusable work"| S["Service"]
    C -->|"Read or save a model"| E["HackForgeDbContext"]
    E <-->|"SQL queries and rows"| D["SQL Server"]
    C -->|"HTTP response"| B
```

| Part | What it does | Example |
| --- | --- | --- |
| Controller | Handles an API request and decides what response to send. | `ParticipationController` checks registration deadlines and capacity. |
| Service | Performs a reusable task. A controller calls it when needed. | `PassMail` builds and sends the QR ticket email. |
| Model | Defines the fields and relationships for a piece of data. | `Registration` holds the event ID, user ID, pass code, and check-in time. |
| Database context | Uses Entity Framework Core to query and save those models. | `HackForgeDbContext` maps registrations to a database table. |

### Example: Register for a hackathon

1. The browser sends `POST /api/hackathons/{id}/register`.
2. `ParticipationController` checks the signed-in user and the event rules. An event can require approval or put applicants on a waitlist.
3. When the rules allow immediate registration, the controller saves a `Registration` and its pass code through `HackForgeDbContext`.
4. `PassMail` attempts to deliver the QR ticket email. The API sends the registration result back so the browser can show the pass or the current application status.


## Run in Visual Studio

1. Open `HackForge.slnx` in a version of Visual Studio with the ASP.NET and web development workload and the .NET 10 SDK.
2. Set `HackForge` as the startup project.
3. Configure the local settings below through **Manage User Secrets** on the project or run the commands from the solution directory in PowerShell.
4. Select the HTTPS launch profile and press **F5**. The project also includes an HTTP profile. Use the URL shown in Visual Studio or the application output.

### Local demo with SQLite

The demo uses a local database and seeds sample accounts and events. Ticket mail goes to a pickup folder on disk.

```powershell
$project = './HackForge.csproj'
$demoPassword = [guid]::NewGuid().ToString('N')
$jwtKey = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
dotnet user-secrets set 'Demo:Enabled' 'true' --project $project
dotnet user-secrets set 'Demo:Password' $demoPassword --project $project
dotnet user-secrets set 'Jwt:Key' $jwtKey --project $project
```

Run with `ASPNETCORE_ENVIRONMENT=Development`. On a fresh demo database, the seeded accounts use the value of `Demo:Password`. Examples include `organizer@hackforge.test`, `participant@hackforge.test`, and `judge@hackforge.test`. An existing demo database retains its existing accounts and passwords. Use `Demo:Database` to select a fresh database file when you want a new demo dataset.

### SQL Server mode

Set `Demo:Enabled` to `false` and configure `ConnectionStrings:DefaultConnection` with the SQL Server instance and database you intend to use. Set `Jwt:Key` to a private signing key. In this mode, the app runs Entity Framework Core migrations at startup. The configured database account needs permission to apply those migrations.

Keep connection strings, signing keys, OAuth credentials, and mail credentials in User Secrets for development or in environment variables for deployment. Environment variable names use double underscores, for example `ConnectionStrings__DefaultConnection` and `Jwt__Key`. Provider settings are under `Google`, `GitHub`, and `Mail`. OAuth credentials and registered callback URLs are required for Google and GitHub sign-in. The callback paths are `/signin-google` and `/signin-github`.

## Project structure

| Path | Responsibility |
| --- | --- |
| `HackForge.slnx` | Visual Studio solution. |
| `HackForge.csproj` | .NET target and NuGet dependencies. |
| `Program.cs` | Sets up database access, authentication, middleware, static files, and API routing. |
| `Controllers/` | API endpoints for accounts, events, registration, teams, staff, and results. |
| `Models/` | C# entities such as users, events, registrations, team memberships, projects, and scores. |
| `Data/` | `HackForgeDbContext`, relationships and indexes, EF Core migrations, and demo seed data. |
| `Services/` | Reusable logic for authentication, mail, account links, scoring, and auditing. |
| `wwwroot/` | HTML, CSS, and JavaScript for the main site, staff workspace, and certificates. |
| `tests/` | Smoke test that starts the application against an isolated database. |

## Find the code by feature

Several database entities used to share `Models/Entities.cs`. In Visual Studio, expand **HackForge → Models** to find individual files such as `AppUser.cs`, `Team.cs`, `Project.cs`, and `Score.cs`. `HackathonEntity.cs` contains the event model used by the API and EF Core. The separate `Hackathon.cs` defines a type in the older `HackForge.Api.Models` namespace.

| File in Services | Where it fits |
| --- | --- |
| `AuthService.cs` | Hashes and checks passwords and issues JWTs. |
| `AccountLinks.cs` | Creates and validates time-limited account links. |
| `GoogleAuth.cs` and `GitHubAuth.cs` | Configure the social sign-in providers. |
| `PassMail.cs` and `GmailTicketSender.cs` | Build entry tickets and deliver email. |
| `RubricScore.cs` | Converts rubric scores into weighted percentages. |
| `OperationsMiddleware.cs` | Records audited requests. |

Other workflows live in the controllers. Start with `ParticipationController.cs` for the path from registration to check-in, `StaffController.cs` for scorecards, and `PlatformController.cs` for public listings and the leaderboard.

## Main database relationships

| Records | How they connect |
| --- | --- |
| Users and skills | `UserSkills` links user accounts to skills. |
| Hackathons and users | `Registrations` links an attendee to an event and stores the pass code and check-in time. The event and user together identify one registration. |
| Registration applications and waitlist | Event settings can require approval or limit capacity. Applications and waitlist entries track those states before confirmation. |
| Teams and projects | A team belongs to a hackathon. `TeamMembers` links users to a team, and a team can have one project. |
| Judges and scores | `Judges` assigns accounts to events. `Judgings` records evaluations of projects. `Scores` stores one mark per criterion for an evaluation. |
| Staff permissions and audit entries | Event assignments determine who can perform staff actions. Audit entries record successful signed-in changes. |

## Main workflows and API routes

| Workflow | Route or entry point |
| --- | --- |
| Sign in with email and password | `POST /api/auth/login` |
| Discover events | `GET /api/hackathons` |
| Read event details | `GET /api/hackathons/{id}/hub` |
| Register or apply | `POST /api/hackathons/{id}/register` |
| View personal passes | `GET /api/registrations/me` |
| Retrieve a QR pass | `GET /api/hackathons/{id}/pass/qr` |
| Check in a pass | `POST /api/hackathons/{id}/check-in` |
| Discover teams and projects | `GET /api/hackathons/{id}/teams` and `GET /api/hackathons/{id}/projects` |
| Save a judge scorecard | `PUT /api/staff/judge/events/{eventId}/scorecards/{teamId}` |
| View rankings | `GET /api/hackathons/{id}/leaderboard` |
| View or print a certificate | Open **Team QR & certificates** from eligible results after the event ends. |

Organizers can configure event information, custom registration questions, approvals, capacity, volunteers, and judging rubrics in the staff workspace. Participants can form teams, submit projects, and use private team discussion. The leaderboard normalizes rubric scores and averages eligible judges' evaluations. Administrators can manage account roles and view the audit log. The event page also supports announcements, Q&A, and sponsor prizes. Certificates show configured sponsor names.

## Build and test

From the solution directory:

```powershell
dotnet build .\HackForge.slnx
node tests/event-registration.mjs
```

The test requires Node.js and starts its own local app process. It checks access control, registration and approval, QR tickets, team flows, judging, and account lifecycle behavior. Test emails are captured locally.

## Deployment and project scope

The live app runs as a container on Railway backed by SQL Server. The repository has a GitHub Actions workflow for the build and smoke test. `/health/live` reports application availability and `/health/ready` checks database connectivity.

The live Seven-Team Showcase used simulated scores and test check-ins. It recorded seven teams, seven ranked submissions, and fourteen check-ins. Mentor booking, external integrations, and uptime alerting remain future work.
