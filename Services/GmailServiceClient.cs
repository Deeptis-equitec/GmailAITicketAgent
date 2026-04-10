using GmailAiTicketAgent.Models;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using System.Net.Mail;
using System.Text;

namespace GmailAiTicketAgent.Services;

public class GmailServiceClient
{
    private readonly GmailService _service;

    public GmailServiceClient(IConfiguration config)
    {
        using var stream = new FileStream(config["Gmail:CredentialsPath"], FileMode.Open);
        var credential = GoogleWebAuthorizationBroker.AuthorizeAsync(
            GoogleClientSecrets.FromStream(stream).Secrets,
            new[] {
                GmailService.Scope.GmailModify,
                GmailService.Scope.GmailSend
            },
            "support@gmail.com",
            CancellationToken.None
        ).Result;

        _service = new GmailService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "Gmail AI Ticket Agent"
        });
    }

    public List<EmailDto> GetTodaysEmails(DateTime dateTime)
    {
        DateTime startDate = dateTime.Date;
        DateTime endDate = startDate.AddDays(1);

        long startUnix = new DateTimeOffset(startDate).ToUnixTimeSeconds();
        long endUnix = new DateTimeOffset(endDate).ToUnixTimeSeconds();

        var request = _service.Users.Messages.List("me");

        request.Q = $"after:{startUnix} before:{endUnix} -from:me -category:promotions -category:social";

        var response = request.Execute();

        var emails = new List<EmailDto>();

        if (response.Messages == null || !response.Messages.Any())
            return emails;

        // Prevent duplicate threads
        var processedThreads = new HashSet<string>();

        foreach (var msgSummary in response.Messages)
        {
            // Get message
            var currentMessage = _service.Users.Messages.Get("me", msgSummary.Id).Execute();

            if (currentMessage == null)
                continue;

            // Skip if thread already processed
            if (!processedThreads.Add(currentMessage.ThreadId))
                continue;

            // Get entire thread
            var thread = _service.Users.Threads.Get("me", currentMessage.ThreadId).Execute();

            if (thread?.Messages == null || !thread.Messages.Any())
                continue;

            // Sort messages oldest → newest
            var sortedMessages = thread.Messages
                .OrderBy(m => m.InternalDate)
                .ToList();

            var threadBuilder = new StringBuilder();

            string originalSender = null;
            string originalSubject = null;

            foreach (var message in sortedMessages)
            {
                var headers = message.Payload?.Headers ?? new List<MessagePartHeader>();

                string msgFrom = headers
                    .FirstOrDefault(h => h.Name.Equals("From", StringComparison.OrdinalIgnoreCase))?.Value
                    ?? "Unknown";

                string msgSubject = headers
                    .FirstOrDefault(h => h.Name.Equals("Subject", StringComparison.OrdinalIgnoreCase))?.Value
                    ?? "(no subject)";

                string msgDate = DateTimeOffset
                    .FromUnixTimeMilliseconds(message.InternalDate ?? 0)
                    .ToString("yyyy-MM-dd HH:mm:ss UTC");

                // Save first sender
                if (originalSender == null)
                {
                    originalSender = msgFrom;
                    originalSubject = msgSubject;
                }

                string msgBody = CleanBody(GetBody(message.Payload));

                threadBuilder.AppendLine($"From: {msgFrom}");
                threadBuilder.AppendLine($"Date: {msgDate}");
                threadBuilder.AppendLine($"Subject: {msgSubject}");
                threadBuilder.AppendLine(new string('-', 60));
                threadBuilder.AppendLine(msgBody.Trim());
                threadBuilder.AppendLine("\n\n");
            }

            string fullThreadText = threadBuilder.ToString().Trim();

            // Latest message info
            var latestHeaders = currentMessage.Payload?.Headers ?? new List<MessagePartHeader>();

            string latestFrom = latestHeaders
                .FirstOrDefault(h => h.Name.Equals("From", StringComparison.OrdinalIgnoreCase))?.Value
                ?? "Unknown";

            string latestSubject = latestHeaders
                .FirstOrDefault(h => h.Name.Equals("Subject", StringComparison.OrdinalIgnoreCase))?.Value
                ?? originalSubject ?? "(no subject)";

            string cleanLatestBody = CleanBody(GetBody(currentMessage.Payload));

            DateTime receivedAt = DateTimeOffset
                .FromUnixTimeMilliseconds(currentMessage.InternalDate ?? 0)
                .DateTime;

            emails.Add(new EmailDto
            {
                MessageId = msgSummary.Id,
                ThreadId = currentMessage.ThreadId,
                From = ExtractEmail(latestFrom),          // latest sender
                RaisedBy = ExtractEmail(originalSender),  // original reporter
                Subject = latestSubject,
                Body = cleanLatestBody,
                FullThreadContent = fullThreadText,
                ReceivedAt = receivedAt,
                IsReply = sortedMessages.Count > 1
            });
        }

        return emails;
    }


    private string ExtractEmail(string fromHeader)
    {
        try
        {
            var mail = new MailAddress(fromHeader);
            return mail.Address;
        }
        catch
        {
            return fromHeader;
        }
    }
    private static string GetBody(Google.Apis.Gmail.v1.Data.MessagePart part)
    {
        if (part == null) return "";

        // Plain text preferred
        if (part.MimeType == "text/plain" && part.Body?.Data != null)
            return Decode(part.Body.Data);

        // HTML fallback
        if (part.MimeType == "text/html" && part.Body?.Data != null)
            return StripHtml(Decode(part.Body.Data));

        if (part.Parts == null) return "";

        foreach (var sub in part.Parts)
        {
            var body = GetBody(sub);
            if (!string.IsNullOrWhiteSpace(body))
                return body;
        }

        return "";
    }

    private static string StripHtml(string html) =>
        System.Text.RegularExpressions.Regex
            .Replace(html, "<.*?>", string.Empty);

    private static string CleanBody(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "";

        string[] cutMarkers =
        {
        "-----Original Message-----",
        "From:",
        "This email and any attachments",
        "Kotak Securities"
    };

        foreach (var m in cutMarkers)
        {
            int idx = body.IndexOf(m, StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
                body = body[..idx];
        }

        return body.Trim();
    }
    public void Reply(string to, string subject, string body)
    {
        var raw =
$@"To: {to}
Subject: {subject}

{body}";

        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
            .Replace("+", "-").Replace("/", "_");

        _service.Users.Messages.Send(
            new Google.Apis.Gmail.v1.Data.Message { Raw = encoded },
            "me").Execute();
    }

    private static string Decode(string data) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(
            data.Replace("-", "+").Replace("_", "/")));
}
