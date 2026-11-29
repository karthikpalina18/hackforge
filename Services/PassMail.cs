using HackForge.Models;
using System.Globalization;
using System.Net.Mime;
using System.Text;
using System.Net;
using System.Net.Mail;
using QRCoder;

namespace HackForge.Services;

public class PassMail(IConfiguration configuration, GmailTicketSender gmail)
{
    public static byte[] Qr(string code)
    {
        using var data = QRCodeGenerator.GenerateQrCode(code, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        return qr.GetGraphic(8);
    }

    public async Task<string> SendText(string recipient, string subject, string body, CancellationToken cancellation)
    {
        var options = configuration.GetSection("Mail");
        var mode = options["Mode"];
        if (mode is not ("Pickup" or "Smtp" or "Gmail")) return "disabled";
        var from = options["From"] ?? (mode == "Pickup" ? "passes@hackforge.test" :
            throw new InvalidOperationException("Mail:From is required for live delivery."));
        using var message = new MailMessage(new MailAddress(from, "HackForge"), new MailAddress(recipient))
        {
            Subject = subject, SubjectEncoding = Encoding.UTF8, Body = body, BodyEncoding = Encoding.UTF8
        };
        if (mode == "Gmail")
        {
            await gmail.Send(message.From!, message.To[0], subject, body, "", null, null, null, cancellation);
            return "sent";
        }
        return await DeliverSmtp(message, options, mode, cancellation);
    }

    public async Task<string> Send(string recipient, Hackathon hackathon, string code, CancellationToken cancellation)
    {
        var options = configuration.GetSection("Mail");
        var mode = options["Mode"];
        if (mode is not ("Pickup" or "Smtp" or "Gmail")) return "disabled";

        var from = options["From"] ?? (mode == "Pickup" ? "passes@hackforge.test" :
            throw new InvalidOperationException("Mail:From is required for live delivery."));
        var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration["Events:TimeZone"] ?? "UTC");
        string FormatDate(DateTime date)
        {
            var utc = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
            return TimeZoneInfo.ConvertTime(utc, zone).ToString("ddd, dd MMM yyyy HH:mm 'UTC'zzz", CultureInfo.InvariantCulture);
        }

        var start = FormatDate(hackathon.StartDate);
        var end = FormatDate(hackathon.EndDate);
        var ticketId = $"HF-{hackathon.Id}-{code[^8..]}";
        var subjectTitle = hackathon.Title.Replace('\r', ' ').Replace('\n', ' ');
        using var message = new MailMessage(new MailAddress(from, "HackForge"), new MailAddress(recipient))
        {
            Subject = $"Your entry ticket · {subjectTitle}",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            Body = $"""
                HACKFORGE · REGISTRATION CONFIRMED

                {hackathon.Title}
                Starts: {start}
                Ends: {end}
                Location: {hackathon.Location}

                Ticket: {ticketId}
                At the entrance, show the attached QR image to check-in staff.
                If the camera cannot scan your QR, staff can enter this code: {code}
                Keep this ticket private.
                """
        };

        var png = Qr(code);
        var contentId = Guid.NewGuid().ToString("N") + "@hackforge";
        static string Encode(string value) => WebUtility.HtmlEncode(value);
        var htmlBody = $"""
            <html lang="en"><body style="margin:0;background:#f5f4ef;color:#17191b;font-family:Arial,sans-serif">
              <div style="max-width:560px;margin:24px auto;padding:24px;background:white;border:1px solid #deded6">
                <p style="font-weight:bold;color:#536a20">HACKFORGE · REGISTRATION CONFIRMED</p>
                <h1 style="font-size:26px">{Encode(hackathon.Title)}</h1>
                <p><strong>Starts:</strong> {Encode(start)}<br><strong>Ends:</strong> {Encode(end)}<br>
                <strong>Location:</strong> {Encode(hackathon.Location)}</p>
                <hr style="border:0;border-top:1px dashed #a9aaa2">
                <p><strong>Entry ticket {Encode(ticketId)}</strong></p>
                <img src="cid:{contentId}" alt="Your personal check-in QR" width="210" height="210">
                <p>Show the QR to check-in staff at the entrance. You can also open the attached QR image.</p>
                <p><strong>Manual check-in code:</strong> <code>{Encode(code)}</code></p>
                <p>Keep this ticket private.</p>
              </div>
            </body></html>
            """;
        var fileName = $"HackForge-ticket-{ticketId}.png";
        if (mode == "Gmail")
        {
            await gmail.Send(message.From!, message.To[0], message.Subject, message.Body, htmlBody,
                png, contentId, fileName, cancellation);
            return "sent";
        }

        var html = AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html);
        html.LinkedResources.Add(new LinkedResource(new MemoryStream(png), "image/png") { ContentId = contentId });
        message.AlternateViews.Add(html);
        message.Attachments.Add(new Attachment(new MemoryStream(png), fileName, "image/png"));

        return await DeliverSmtp(message, options, mode, cancellation);
    }

    private static async Task<string> DeliverSmtp(MailMessage message, IConfigurationSection options, string mode,
        CancellationToken cancellation)
    {
        using var client = new SmtpClient();
        if (mode == "Pickup")
        {
            var folder = Path.GetFullPath(options["PickupDirectory"] ?? "App_Data/mail");
            Directory.CreateDirectory(folder);
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = folder;
        }
        else
        {
            client.Host = options["Host"] ?? throw new InvalidOperationException("Mail:Host is required.");
            client.Port = options.GetValue("Port", 587);
            client.EnableSsl = true;
            if (options["Username"] is { Length: > 0 } username)
                client.Credentials = new NetworkCredential(username, options["Password"]);
        }

        await client.SendMailAsync(message, cancellation);
        return mode == "Pickup" ? "captured" : "sent";
    }
}
