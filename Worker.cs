using GmailAiTicketAgent.Models;
using GmailAiTicketAgent.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

public class Worker : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly GmailServiceClient _gmail;
    private readonly AiService _ai;
    private readonly TicketRepository _repo;
    private readonly ILogger<Worker> _logger;
    private readonly int _escalationDaysThreshold = 3; // Configurable: tickets older than this get escalated

    public Worker(
        GmailServiceClient gmail,
        AiService ai,
        TicketRepository repo,
        ILogger<Worker> logger,
        IConfiguration configuration)
    {
        _gmail = gmail;
        _ai = ai;
        _repo = repo;
        _logger = logger;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var configDate = _configuration["EmailSettings:FetchDate"];

                DateTime fetchDate;

                if (string.IsNullOrEmpty(configDate))
                {
                    fetchDate = DateTime.UtcNow.Date;
                }
                else
                {
                    fetchDate = DateTime.Parse(configDate);
                }

                // Step 1: Process new emails
                var emails = _gmail.GetTodaysEmails(fetchDate);
                foreach (var email in emails)
                {
                    await ProcessEmailAsync(email);
                }

                // Step 2: Check for escalations on existing tickets
                await CheckForEscalationsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in worker execution");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private async Task ProcessEmailAsync(EmailDto email)
    {
        // Analyze the email using AI (this handles classification and summary)
        var aiResult = await _ai.AnalyzeAsync(email);

        // Skip if categorized as ignore
        if (string.Equals(aiResult?.Category, "Ignore", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Skipping non-support email: {Subject}", email.Subject);
            return;
        }

        // Check for existing ticket
        var existingTicket = _repo.GetByMessageId(email.MessageId);
        if (existingTicket != null)
        {
            _repo.SaveAiSummary(
                existingTicket.TicketId,
                aiResult.Summary,
                aiResult.Category,
                aiResult.Priority,
                discussionAge: GetDiscussionAge(existingTicket.CreatedOn),
                pendingWith: GetPendingWith(email),
                modelUsed: "gpt-4o-mini"
            );
            _logger.LogInformation("Updated existing ticket {TicketId} for email {MessageId}", existingTicket.TicketId, email.MessageId);

            // Optionally reply to acknowledge update
            // _gmail.Reply(email.From, $"Ticket #{existingTicket.TicketId} Updated", $"Your update has been noted. Current priority: {aiResult.Priority}");
            return;
        }

        // Create new ticket
        int ticketId = _repo.Create(
            email.MessageId,
            email.From,
            email.RaisedBy ?? email.From, // Fallback if RaisedBy is null
            email.Subject,
            aiResult.Summary,
            aiResult.Category,
            aiResult.Priority,
            aiResult.Product ?? "Unknown",
            email.ReceivedAt);

        _repo.SaveAiSummary(
            ticketId,
            aiResult.Summary,
            aiResult.Category,
            aiResult.Priority,
            discussionAge: "New",
            pendingWith: GetPendingWith(email),
            modelUsed: "gpt-4o-mini"
        );

        _logger.LogInformation("Created new ticket {TicketId} for email {MessageId}", ticketId, email.MessageId);

        // Reply to confirm ticket creation
        //_gmail.Reply(
        //    email.From,
        //    $"Ticket Created - #{ticketId}",
        //    $"Your ticket #{ticketId} has been created.\nPriority: {aiResult.Priority}\nSummary: {aiResult.Summary}");
    }

    private async Task CheckForEscalationsAsync()
    {
        var openTickets = _repo.GetOpenTicketsOlderThan(_escalationDaysThreshold); // You'll add this repo method
        foreach (var ticket in openTickets)
        {
            var escalationReason = $"Ticket open for {GetDiscussionAge(ticket.CreatedOn)} without resolution.";
            _repo.EscalateTicket(ticket.TicketId, escalationReason); // You'll add this repo method

            // Optionally notify support or client
            //_gmail.SendToSupport(
            //    "escalations@yourcompany.com",
            //    $"Escalation Alert - Ticket #{ticket.TicketId}",
            //    $"Ticket {ticket.TicketId} has been escalated: {escalationReason}\nSummary: {ticket.Summary}");

            _logger.LogWarning("Escalated ticket {TicketId}: {Reason}", ticket.TicketId, escalationReason);
        }
    }

    private static string GetDiscussionAge(DateTime createdOn)
    {
        var days = (DateTime.UtcNow.Date - createdOn.Date).Days;
        return days == 0 ? "Today" : $"{days} day(s)";
    }

    private static string GetPendingWith(EmailDto email)
    {
        return email.IsReply ? "Support Team" : "Client";
    }
}