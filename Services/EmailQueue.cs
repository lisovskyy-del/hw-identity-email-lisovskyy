using System.Threading.Channels;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Identity;
using MimeKit;

namespace AspNetEmailConfirmation.Services;

public record EmailMessage(string ToEmail, string Subject, string HtmlBody);

public class QueuedEmailSender(ChannelWriter<EmailMessage> writer) : IEmailSender<AppUser>
{
    public Task SendConfirmationLinkAsync(AppUser user, string email, string confirmationLink) =>
        writer.WriteAsync(new EmailMessage(
            email,
            "Confirm your email",
            $"<p>Click to confirm: <a href=\"{confirmationLink}\">{confirmationLink}</a></p>")).AsTask();

    public Task SendPasswordResetLinkAsync(AppUser user, string email, string resetLink) =>
        writer.WriteAsync(new EmailMessage(
            email,
            "Reset your password",
            $"<p>Click to reset password: <a href=\"{resetLink}\">{resetLink}</a></p>")).AsTask();

    public Task SendPasswordResetCodeAsync(AppUser user, string email, string resetCode) =>
        writer.WriteAsync(new EmailMessage(
            email,
            "Password reset code",
            $"<p>Your reset code: <b>{resetCode}</b></p>")).AsTask();
}

public class EmailBackgroundWorker(
    ChannelReader<EmailMessage> reader,
    ILogger<EmailBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var msg in reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var mime = new MimeMessage();
                mime.From.Add(new MailboxAddress("Identity Demo", "noreply@localhost"));
                mime.To.Add(MailboxAddress.Parse(msg.ToEmail));
                mime.Subject = msg.Subject;
                mime.Body = new TextPart("html") { Text = msg.HtmlBody };

                using var client = new SmtpClient();
                await client.ConnectAsync("localhost", 1025, false, stoppingToken);
                await client.SendAsync(mime, stoppingToken);
                await client.DisconnectAsync(true, stoppingToken);

                logger.LogInformation("[SMTP] Sent '{Subject}' to {Email}", msg.Subject, msg.ToEmail);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[SMTP] Failed to send email to {Email}", msg.ToEmail);
            }
        }
    }
}