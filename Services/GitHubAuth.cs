using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;

namespace HackForge.Services;

public static class GitHubAuth
{
    public const string Scheme = "GitHub";
    public const string TemporaryCookie = "HackForgeGitHub";
    public const string SubjectClaim = "urn:hackforge:github:subject";

    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["GitHub:ClientId"]) &&
        !string.IsNullOrWhiteSpace(configuration["GitHub:ClientSecret"]);

    public static void AddGitHubSignIn(this AuthenticationBuilder authentication, IConfiguration configuration)
    {
        if (!IsConfigured(configuration)) return;

        authentication.AddCookie(TemporaryCookie, options =>
        {
            options.Cookie.Name = "__Host-HackForgeGitHub";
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
            options.ClientId = configuration["GitHub:ClientId"]!;
            options.ClientSecret = configuration["GitHub:ClientSecret"]!;
            options.CallbackPath = "/signin-github";
            options.AuthorizationEndpoint = "https://github.com/login/oauth/authorize";
            options.TokenEndpoint = "https://github.com/login/oauth/access_token";
            options.UserInformationEndpoint = "https://api.github.com/user";
            options.UsePkce = true;
            options.SaveTokens = false;
            options.Scope.Add("read:user");
            options.Scope.Add("user:email");
            options.Events = new OAuthEvents
            {
                OnCreatingTicket = async context =>
                {
                    var cancellation = context.HttpContext.RequestAborted;
                    async Task<JsonDocument> Read(string url)
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, url);
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
                        request.Headers.UserAgent.ParseAdd("HackForge/1.0");
                        request.Headers.Accept.ParseAdd("application/vnd.github+json");
                        using var response = await context.Backchannel.SendAsync(request, cancellation);
                        response.EnsureSuccessStatusCode();
                        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellation),
                            cancellationToken: cancellation);
                    }

                    using var profile = await Read(context.Options.UserInformationEndpoint);
                    using var addresses = await Read("https://api.github.com/user/emails?per_page=100");
                    var primary = addresses.RootElement.EnumerateArray().FirstOrDefault(item =>
                        item.GetProperty("primary").ValueKind == JsonValueKind.True &&
                        item.GetProperty("verified").ValueKind == JsonValueKind.True);
                    var email = primary.ValueKind == JsonValueKind.Object
                        ? primary.GetProperty("email").GetString()?.Trim().ToLowerInvariant() : null;
                    if (!profile.RootElement.TryGetProperty("id", out var id) || !id.TryGetInt64(out var number) ||
                        number <= 0 || string.IsNullOrWhiteSpace(email) || email.Length > 180)
                    {
                        context.Fail("GitHub did not provide a verified primary email and valid account identifier.");
                        return;
                    }

                    context.Identity!.AddClaim(new Claim(SubjectClaim, "github:" + number));
                    context.Identity.AddClaim(new Claim(ClaimTypes.Email, email));
                    var name = profile.RootElement.GetProperty("name").GetString() ??
                        profile.RootElement.GetProperty("login").GetString();
                    if (!string.IsNullOrWhiteSpace(name)) context.Identity.AddClaim(new Claim(ClaimTypes.Name, name));
                },
                OnRemoteFailure = context =>
                {
                    context.HandleResponse();
                    context.Response.Redirect("/google-sign-in.html?provider=github&error=github");
                    return Task.CompletedTask;
                }
            };
        });
    }
}
