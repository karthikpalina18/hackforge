# HackForge

HackForge is an ASP.NET Core and SQL Server application for running hackathons. It includes public event pages, participant profiles, teams, project submissions, weighted judging, QR passes and check-in, and team results and certificates.

## Local development

Install the .NET 10 SDK and Node.js 22, then run:

```sh
dotnet build
node tests/event-registration.mjs
```

The smoke test starts an isolated SQLite demo, generates temporary credentials, and captures ticket email locally. It covers event settings, organizer access, a full event's waitlist, QR ticket generation, and attendance export.

## Production configuration

Run from the included Dockerfile with SQL Server. Set the connection string and JWT signing key through the hosting provider's environment variables. The app applies Entity Framework migrations on startup. Configure Gmail or SMTP transport for ticket delivery and use a separate Google OAuth client for participant sign-in. Keep all production credentials in the hosting provider's secret store.
