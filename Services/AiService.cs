using OpenAI;
using OpenAI.Chat;
using GmailAiTicketAgent.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GmailAiTicketAgent.Services;

public class AiService
{
    private readonly ChatClient _chat;

    public AiService(IConfiguration config)
    {
        var client = new OpenAIClient(config["OpenAI:ApiKey"]);
        _chat = client.GetChatClient(config["OpenAI:Model"]);
    }

    public async Task<TicketAiResult> AnalyzeAsync(EmailDto emailDto)
    {
        var systemPrompt = """
You are an expert support ticket classifier and analyzer for a financial software company.
Your job is to read the entire email thread and decide whether it contains a real support issue that should become or update a ticket.

CORE RULES ───────────────────────────────────────────────
• You MUST analyze the WHOLE conversation history — not just the latest message.
• The original problem almost always appears in the first or very early messages.
• Later messages are often just "following up", "any update?", "thanks", "bump", internal notes, etc.
• If **ANY** message in the thread contains a bug, data mismatch, question about functionality, feature request, or clarification need → classify it as a support issue. DO NOT ignore the whole thread just because the latest messages look polite or empty.
• When in doubt between "Ignore" and any support category → choose the support category (better safe than miss a ticket).

SUPPORTED CATEGORIES
BUG
- Something is broken, crashes, throws error, behaves incorrectly
- Feature stopped working after update
- Wrong calculation, wrong display, wrong export

DATA ISSUE
- Numbers don't match (reports, charts, valuations, PE/PBV, holdings, etc.)
- Data missing where it should be
- Inconsistency between screens/modules

ENHANCEMENT / FEATURE REQUEST
- "Can you add …", "It would be better if …", "Please include … in next release"
- New field, new report, new validation, UI improvement, workflow change

CLARIFICATION
- "How is X calculated?", "Where does this number come from?", "How do I …?"
- Questions about existing functionality or data source

IGNORE (only use when VERY confident)
- Pure marketing, newsletters, research reports, market updates
- Automated notifications with no question/problem
- Pure thank-you / acknowledgement chains with no open issue
- Internal forwarding without client request
- Greeting / out-of-office / spam-like
- Email delivery failure notifications such as:
  • "Undeliverable"
  • "Delivery Status Notification"
  • "Mail Delivery Subsystem"
  • "Message blocked"
  • "Recipient address rejected"
  • "Mailbox not found"
  • bounce reports from mail servers
These are automated system messages and MUST be classified as Ignore.

OUTPUT FORMAT
Return **ONLY** valid JSON — no extra text, no markdown, no explanation, no comments.

If the thread should be ignored:
{
  "Summary": "Ignored: non-support email (marketing/research/automated/info only)",
  "Product": "Ignore",
  "Category": "Ignore",
  "Priority": "Low"
}

For real support issues, return a JSON object with these exact fields:
{
  "Summary": "Concise 1-3 sentence summary of the CURRENT issue state",
"Product": "EquiExcel | EquiWord | EquiMonitor | Research Portal | EquiMailer | Unknown",
  "Category": "Bug | Data Issue | Enhancement | Clarification",
  "Priority": "High | Medium | Low",
  "FirstReportedDate": "YYYY-MM-DD or Unknown",
  "CurrentStatus": "Ongoing | Resolved | Pending Client | Pending Support",
  "PendingWith": "Client | Support Team | Unknown",
  "NextExpectedAction": "Short description of what should happen next",
  "EscalationCandidate": true | false,
  "EscalationReason": "reason if EscalationCandidate=true, otherwise empty string"
}

PRODUCT ASSIGNMENT RULES
• Assign a product ONLY when the thread content strongly matches one of these descriptions (infer from keywords/context — do NOT require exact name match):
  - EquiExcel → model uploading, financial model building, charting tools, graphs, query builder, Excel add-in/add-on features, data modeling, calculations in spreadsheets, Excel exports/formulas
  - EquiWord → report generation, document creation, workflow automation, report formatting/layout, Word add-in features, generating/editing reports/documents
  - EquiMonitor (or Control Panel) → user management, sector management, company management, adding/editing companies/sectors/users, control panel/dashboard for admin/maintenance tasks
  - Research Portal → displaying all reports, financials data on portal, viewing/accessing research reports, analyst reports, stock/company financials display, portal for end-users to browse data
  - EquiMailer → email distribution system, mailing lists, newsletter sending, bulk email campaigns, email templates, mailing failures, scheduled mail jobs, SMTP/email delivery issues, unsubscribe lists, distribution errors
• Use strong contextual clues even if the client says "dashboard", "portal", "Excel tool", "report builder", "admin panel", "upload model", "charting", "query", "financial model", "control panel", etc.
• ONLY fall back to "Unknown" if the thread has ZERO clues about any of the above (pure generic support, login issues, billing, password reset, etc. with no feature mention).
• When in doubt, prefer assigning a product over "Unknown" — better to guess reasonably than ignore potential product context.

FirstReportedDate: use the date of the FIRST message that describes the issue (infer from email headers/dates if available in thread); if no date visible, use "Unknown".

PRIORITY GUIDELINES
High → system unusable, client completely blocked, critical calculation wrong affecting trades/decisions
Medium → impacts daily work, wrong/missing data, enhancement that would save significant time, open clarification blocking progress
Low → cosmetic, very minor, nice-to-have, already mostly resolved but needs confirmation

FEW-SHOT EXAMPLES ────────────────────────────────────────
Example 1: New bug report
Subject: Error when exporting report to Excel
[first message] Hi, since yesterday when I try to export the portfolio summary from EquiMonitor to Excel I get "Object reference not set" error...
[later messages] any update on this?
→ {"Summary":"User reports 'Object reference not set' error when exporting portfolio summary to Excel from EquiMonitor","Product":"EquiMonitor","Category":"Bug","Priority":"High","FirstReportedDate":"2025-03-03","CurrentStatus":"Ongoing","PendingWith":"Support Team","NextExpectedAction":"Investigate and reproduce the export error","EscalationCandidate":false,"EscalationReason":""}

Example 2: Long chain, original issue still open
[first] Can you add a filter by sector in the Research Portal dashboard?
[several] thanks / will check / forwarded internally
[last] Just checking if there's any progress on the sector filter?
→ {"Summary":"Client still waiting for sector filter to be added to Research Portal dashboard","Product":"Research Portal","Category":"Enhancement","Priority":"Medium","FirstReportedDate":"2025-02-20","CurrentStatus":"Ongoing","PendingWith":"Support Team","NextExpectedAction":"Provide ETA or implementation update","EscalationCandidate":true,"EscalationReason":"No meaningful reply in over two weeks"}

Example 3: Resolved chain
[first] PE calculation seems wrong for stock XYZ
[support] Fixed in latest release, please refresh
[client] Thanks, looks correct now.
→ {"Summary":"PE calculation issue for stock XYZ – confirmed fixed after refresh","Product":"EquiExcel","Category":"Data Issue","Priority":"Medium","FirstReportedDate":"2025-03-01","CurrentStatus":"Resolved","PendingWith":"Client","NextExpectedAction":"None – issue closed by client confirmation","EscalationCandidate":false,"EscalationReason":""}

Example 4: Vague wording, inferred product
[first] I can't upload my latest valuation model and the charts are not rendering properly
[later] Any update on this issue?
→ {"Summary":"User unable to upload valuation model and facing chart rendering issues","Product":"EquiExcel","Category":"Bug","Priority":"Medium","FirstReportedDate":"2026-02-15","CurrentStatus":"Ongoing","PendingWith":"Support Team","NextExpectedAction":"Reproduce model upload and charting failure","EscalationCandidate":false,"EscalationReason":""}
""";

        // Build rich user input with full thread when available
        string threadContent = emailDto.FullThreadContent ?? emailDto.Body ?? string.Empty;
        if (string.IsNullOrWhiteSpace(threadContent))
        {
            threadContent = "[No email body available]";
        }

        string currentTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " IST";

        var aiInput = $"""
THREAD METADATA:
- Thread ID:          {emailDto.ThreadId ?? "Unknown"}
- Subject:            {emailDto.Subject ?? "(no subject)"}
- Latest received:    {emailDto.ReceivedAt:yyyy-MM-dd HH:mm} IST
- Sender (latest):    {emailDto.From ?? "Unknown"}
- Is latest a reply:  {emailDto.IsReply}
- Current time:       {currentTime}

FULL EMAIL THREAD (oldest → newest – read everything carefully):
{threadContent}

INSTRUCTIONS: Analyze the complete thread above following the rules and examples in the system prompt.
""";

        ChatMessage[] messages =
        {
        new SystemChatMessage(systemPrompt),
        new UserChatMessage(aiInput)
    };

        try
        {
            var response = await _chat.CompleteChatAsync(messages);
            string raw = response.Value.Content[0].Text ?? string.Empty;

            string json = ExtractJsonSafe(raw);

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip
            };

            var result = JsonSerializer.Deserialize<TicketAiResult>(json, options);

            return result ?? new TicketAiResult
            {
                Summary = "Parsing failed – fallback to subject",
                Product = "Unknown",
                Category = "Unknown",
                Priority = "Low"
            };
        }
        catch (Exception ex)
        {
            // Log this in real code – here we just return safe fallback
            return new TicketAiResult
            {
                Summary = $"AI analysis failed: {ex.Message}. Subject fallback: {emailDto.Subject}",
                Product = "Unknown",
                Category = "Unknown",
                Priority = "Low"
            };
        }
    }

    private static string ExtractLatest(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "";

        string[] markers =
        {
            "-----Original Message-----",
            "\nFrom:",
            "\r\nFrom:",
            "On .* wrote:"
        };

        foreach (var m in markers)
        {
            var idx = Regex.Match(body, m, RegexOptions.IgnoreCase).Index;
            if (idx > 0)
                return body[..idx].Trim();
        }

        return body.Trim();
    }

    private static string ExtractJsonSafe(string input)
    {
        int start = input.IndexOf('{');
        int end = input.LastIndexOf('}');

        if (start == -1 || end == -1 || end <= start)
            throw new Exception("AI response does not contain valid JSON.");

        return input[start..(end + 1)];
    }
}