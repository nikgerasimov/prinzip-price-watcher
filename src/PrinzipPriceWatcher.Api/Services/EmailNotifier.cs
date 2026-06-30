using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace PrinzipPriceWatcher.Api.Services;

public interface IEmailNotifier
{
    Task SendPriceChangeNotificationAsync(
        string email,
        string apartmentUrl,
        decimal oldPrice,
        decimal newPrice,
        CancellationToken cancellationToken = default);
}

public class SmtpEmailNotifier(IConfiguration configuration, ILogger<SmtpEmailNotifier> logger) : IEmailNotifier
{
    public async Task SendPriceChangeNotificationAsync(
        string email,
        string apartmentUrl,
        decimal oldPrice,
        decimal newPrice,
        CancellationToken cancellationToken = default)
    {
        var host = configuration["Email:SmtpHost"];
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Email:SmtpHost is not configured.");
        }

        var port = configuration.GetValue("Email:SmtpPort", 587);
        var useSsl = configuration.GetValue("Email:UseSsl", true);
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        var from = configuration["Email:From"] ?? username ?? "noreply@prinzip-price-watcher.local";

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = "Изменилась цена квартиры на prinzip.su";
        message.Body = new TextPart("plain")
        {
            Text = $"""
                    Здравствуйте!

                    Цена на квартиру изменилась:
                    {apartmentUrl}

                    Было: {oldPrice:N2} ₽
                    Стало: {newPrice:N2} ₽

                    —
                    Prinzip Price Watcher
                    """
        };

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, useSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, cancellationToken);

        if (!string.IsNullOrWhiteSpace(username))
        {
            await client.AuthenticateAsync(username, password, cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);

        logger.LogInformation("Price change notification sent to {Email} for {Url}", email, apartmentUrl);
    }
}

public class FileEmailNotifier(IConfiguration configuration, ILogger<FileEmailNotifier> logger) : IEmailNotifier
{
    public async Task SendPriceChangeNotificationAsync(
        string email,
        string apartmentUrl,
        decimal oldPrice,
        decimal newPrice,
        CancellationToken cancellationToken = default)
    {
        var directory = configuration["Email:FileOutputDirectory"] ?? "/app/data/emails";
        Directory.CreateDirectory(directory);

        var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.eml";
        var path = Path.Combine(directory, fileName);
        var body = $"""
                    To: {email}
                    Subject: Изменилась цена квартиры на prinzip.su

                    Здравствуйте!

                    Цена на квартиру изменилась:
                    {apartmentUrl}

                    Было: {oldPrice:N2} ₽
                    Стало: {newPrice:N2} ₽
                    """;

        await File.WriteAllTextAsync(path, body, cancellationToken);
        logger.LogInformation("Notification written to {Path} for {Email}", path, email);
    }
}
