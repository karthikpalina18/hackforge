using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;

namespace HackForge.Services;

public static class GoogleAuth
{
    public const string Scheme = "Google";
    public const string TemporaryCookie = "HackForgeGoogle";
    public const string SubjectClaim = "urn:hackforge:google:subject";

    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Google:ClientId"]) &&
        !string.IsNullOrWhiteSpace(configuration["Google:ClientSecret"]);

    public static void AddGoogleSignIn(this AuthenticationBuilder authentication, IConfiguration configuration)
    {
        if (!IsConfigured(configuration)) return;

        authentication.AddCookie(TemporaryCookie, options =>
        {
            options.Cookie.Name = "__Host-HackForgeGoogle";
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            options.SlidingExpiration = false;
        });

        authentication.AddOAuth(Scheme, options =>
        {
            options.SignInScheme = TemporaryCookie;
            options.ClientId = configuration["Google:ClientId"]!;
            options.ClientSecret = configuration["Google:ClientSecret"]!;
            options.CallbackPath = "/signin-google";
            options.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
            options.TokenEndpoint = "https://oauth2.googleapis.com/token";
            options.UserInformationEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
            options.UsePkce = true;
            options.SaveTokens = false;
            options.Scope.Add("openid");
            options.Scope.Add("email");
            options.Scope.Add("profile");
            options.Events = new OAuthEvents
            {
                OnCreatingTicket = async context =>
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
                    using var response = await context.Backchannel.SendAsync(request, context.HttpContext.RequestAborted);
                    response.EnsureSuccessStatusCode();

                    using var identity = await JsonDocument.ParseAsync(
                        await response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted),
                        cancellationToken: context.HttpContext.RequestAborted);
                    var profile = identity.RootElement;
                    var subject = profile.GetProperty("sub").GetString();
                    var email = profile.GetProperty("email").GetString()?.Trim().ToLowerInvariant();
                    if (!profile.TryGetProperty("email_verified", out var verified) || verified.ValueKind != JsonValueKind.True ||
                        string.IsNullOrWhiteSpace(subject) || subject.Length > 255 || string.IsNullOrWhiteSpace(email) || email.Length > 180)
                    {
                        context.Fail("Google did not return a verified email and valid account identifier.");
                        return;
                    }

                    // A fixed-case digest preserves Google's case-sensitive subject on SQL Server.
                    var subjectKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)));
                    context.Identity!.AddClaim(new Claim(SubjectClaim, subjectKey));
                    context.Identity.AddClaim(new Claim(ClaimTypes.Email, email));
                    if (profile.TryGetProperty("name", out var name) && name.GetString() is { } displayName)
                        context.Identity.AddClaim(new Claim(ClaimTypes.Name, displayName));
                },
                OnRemoteFailure = context =>
                {
                    context.HandleResponse();
                    context.Response.Redirect("/google-sign-in.html?error=google");
                    return Task.CompletedTask;
                }
            };
        });
    }
}
