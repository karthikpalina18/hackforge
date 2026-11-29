using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace HackForge.Services;

public class GmailTicketSender(HttpClient client, IConfiguration configuration)
{
    public async Task Send(MailAddress from, MailAddress to, string subject, string text, string html,
        byte[]? qr, string? contentId, string? fileName, CancellationToken cancellation)
    {
        var options = configuration.GetSection("Mail:Gmail");
        string Required(string key) => options[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Missing Mail:Gmail:{key}.");

        using var credentials = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = Required("ClientId"),
            ["client_secret"] = Required("ClientSecret"),
            ["refresh_token"] = Required("RefreshToken")
        });
        using var exchange = await client.PostAsync("https://oauth2.googleapis.com/token", credentials, cancellation);
        exchange.EnsureSuccessStatusCode();
        using var token = await JsonDocument.ParseAsync(await exchange.Content.ReadAsStreamAsync(cancellation),
            cancellationToken: cancellation);
        if (!token.RootElement.TryGetProperty("access_token", out var accessToken) ||
            string.IsNullOrWhiteSpace(accessToken.GetString()))
            throw new InvalidOperationException("Google did not return a Gmail access token.");

        var mime = BuildMime(from, to, subject, text, html, qr, contentId, fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://gmail.googleapis.com/gmail/v1/users/me/messages/send");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.GetString());
        request.Content = JsonContent.Create(new { raw = Base64Url(mime) });
        using var result = await client.SendAsync(request, cancellation);
        result.EnsureSuccessStatusCode();
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static byte[] BuildMime(MailAddress from, MailAddress to, string subject, string text, string html,
        byte[]? qr, string? contentId, string? fileName)
    {
        var mixed = "mixed-" + Guid.NewGuid().ToString("N");
        var alternative = "alternative-" + Guid.NewGuid().ToString("N");
        var related = "related-" + Guid.NewGuid().ToString("N");
        var message = new StringBuilder();
        void Line(string value = "") => message.Append(value).Append("\r\n");
        void Part(string type, byte[] bytes, string? disposition = null, string? cid = null)
        {
            Line("Content-Type: " + type);
            Line("Content-Transfer-Encoding: base64");
            if (disposition is not null) Line("Content-Disposition: " + disposition);
            if (cid is not null) Line($"Content-ID: <{cid}>");
            Line();
            Line(Convert.ToBase64String(bytes, Base64FormattingOptions.InsertLineBreaks));
        }

        Line($"From: HackForge <{from.Address}>");
        Line($"To: <{to.Address}>");
        Line("Date: " + DateTimeOffset.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss +0000", CultureInfo.InvariantCulture));
        Line($"Message-ID: <{Guid.NewGuid():N}@{from.Host}>");
        Line("Subject:");
        // Fold encoded words on Unicode rune boundaries, including for long event titles.
        var subjectLength = 0;
        var subjectPart = new StringBuilder();
        void WriteSubjectPart()
        {
            Line(" =?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(subjectPart.ToString())) + "?=");
            subjectPart.Clear();
            subjectLength = 0;
        }
        foreach (var rune in subject.EnumerateRunes())
        {
            if (subjectLength + rune.Utf8SequenceLength > 42) WriteSubjectPart();
            subjectPart.Append(rune.ToString());
            subjectLength += rune.Utf8SequenceLength;
        }
        if (subjectLength > 0) WriteSubjectPart();
        Line("MIME-Version: 1.0");
        if (qr is null)
        {
            Part("text/plain; charset=UTF-8", Encoding.UTF8.GetBytes(text));
            return Encoding.UTF8.GetBytes(message.ToString());
        }
        Line($"Content-Type: multipart/mixed; boundary=\"{mixed}\"");
        Line();
        Line("--" + mixed);
        Line($"Content-Type: multipart/alternative; boundary=\"{alternative}\"");
        Line();
        Line("--" + alternative);
        Part("text/plain; charset=UTF-8", Encoding.UTF8.GetBytes(text));
        Line("--" + alternative);
        Line($"Content-Type: multipart/related; boundary=\"{related}\"");
        Line();
        Line("--" + related);
        Part("text/html; charset=UTF-8", Encoding.UTF8.GetBytes(html));
        Line("--" + related);
        Part("image/png", qr, "inline", contentId);
        Line("--" + related + "--");
        Line("--" + alternative + "--");
        Line("--" + mixed);
        Part("image/png", qr, $"attachment; filename=\"{fileName}\"");
        Line("--" + mixed + "--");
        return Encoding.UTF8.GetBytes(message.ToString());
    }
}
