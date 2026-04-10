using GmailAiTicketAgent.Models;
using Google.Apis.Gmail.v1.Data;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Net.Sockets;

namespace GmailAiTicketAgent.Services;

public class TicketRepository
{
    private readonly string _conn;

    public TicketRepository(IConfiguration config)
    {
        _conn = config.GetConnectionString("Db");
    }

    public bool Exists(string messageId)
    {
        using var con = new SqlConnection(_conn);
        con.Open();

        var cmd = new SqlCommand(
            "SELECT 1 FROM querytickets WHERE GmailMessageId=@id", con);
        cmd.Parameters.AddWithValue("@id", messageId);

        return cmd.ExecuteScalar() != null;
    }

    public int Create(string GmailMessageId, string ClientEmail,string RaisedBy, string Subject, string Summary, string Category, string Priority,string Product,DateTime ReceivedAt)
    {
        try
        {
            string Status = "Open";
            using var con = new SqlConnection(_conn);
            con.Open();
            var cmd = new SqlCommand(@"InsertQueryTicket", con);
            cmd.CommandType = System.Data.CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@GmailMessageId", GmailMessageId);
            cmd.Parameters.AddWithValue("@ClientEmail", ClientEmail);
            cmd.Parameters.AddWithValue("@RaisedBy", RaisedBy);
            cmd.Parameters.AddWithValue("@Subject", Subject);
            cmd.Parameters.AddWithValue("@Summary", Summary);
            cmd.Parameters.AddWithValue("@Category", Category);
            cmd.Parameters.AddWithValue("@Priority", Priority);
            cmd.Parameters.AddWithValue("@Status", Status);
            cmd.Parameters.AddWithValue("@Product", Product);
            cmd.Parameters.AddWithValue("@ReceivedAt", ReceivedAt);
            var result = cmd.ExecuteScalar();

            return Convert.ToInt32(result);
        }
        catch (Exception ex)
        {
            // Log the exception (consider using a logging framework)
            Console.WriteLine($"Error creating ticket: {ex.Message}");
            return -1; // Indicate failure
        }
    }

    public int SaveAiSummary(long ticketId,string Summary,string Category,string Priority,string discussionAge,string pendingWith,string modelUsed)
    {
        try
        {
            using var con = new SqlConnection(_conn);
            using var cmd = new SqlCommand("dbo.usp_SaveTicketAiSummary", con);

            cmd.CommandType = CommandType.StoredProcedure;

            cmd.Parameters.AddWithValue("@TicketId", ticketId);
            cmd.Parameters.AddWithValue("@Summary", Summary);
            cmd.Parameters.AddWithValue("@Category", Category);
            cmd.Parameters.AddWithValue("@Priority", Priority);
            cmd.Parameters.AddWithValue("@DiscussionAge", discussionAge);
            cmd.Parameters.AddWithValue("@PendingWith", pendingWith);
            cmd.Parameters.AddWithValue("@ModelUsed", "gpt-4o-mini");

            con.Open();
            var result = cmd.ExecuteScalar();
            return Convert.ToInt32(result);
        }
        catch (Exception ex)
        {
            // Log the exception (consider using a logging framework)
            Console.WriteLine($"Error saving AI summary: {ex.Message}");
            return -1; // Indicate failure
        }
    }

    public Ticket? GetByMessageId(string messageId)
    {
        using var con = new SqlConnection(_conn);
        using var cmd = new SqlCommand("dbo.usp_GetTicketByMessageId", con);

        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.AddWithValue("@MessageId", messageId);

        con.Open();

        using var reader = cmd.ExecuteReader();

        if (!reader.Read())
            return null;

        return new Ticket
        {
            TicketId = reader.GetInt32(reader.GetOrdinal("TicketId")),
            GmailMessageId = reader.GetString(reader.GetOrdinal("GmailMessageId")),
            ClientEmail = reader.GetString(reader.GetOrdinal("ClientEmail")),
            Subject = reader.GetString(reader.GetOrdinal("Subject")),
            CreatedOn = reader.GetDateTime(reader.GetOrdinal("CreatedOn"))
        };
    }

    // Get open tickets older than X days
    public List<Ticket> GetOpenTicketsOlderThan(int days)
    {
        var cutoff = DateTime.UtcNow.AddDays(-days);
        var tickets = new List<Ticket>();
        using var con = new SqlConnection(_conn);
        con.Open();

        using var cmd = new SqlCommand("dbo.usp_GetOlderTicketsForEscalation", con);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.Parameters.AddWithValue("@Status", "Open");
        cmd.Parameters.AddWithValue("@CutOffDate", cutoff);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            tickets.Add(new Ticket
            {
                TicketId = reader.GetInt32(reader.GetOrdinal("Id")),
                ClientEmail = reader.GetString(reader.GetOrdinal("ClientEmail")),
                Subject = reader.GetString(reader.GetOrdinal("Subject")),
                CreatedOn = reader.GetDateTime(reader.GetOrdinal("Createdon"))
            });
        }
        return tickets;
    }

    public int EscalateTicket(long TicketId, string EscalationReason)
    {
        using var con = new SqlConnection(_conn);
        using var cmd = new SqlCommand("dbo.usp_UpdateEscalationStatus", con);

        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.AddWithValue("@TicketId", TicketId);
        cmd.Parameters.AddWithValue("@Status", "Escalated");
        cmd.Parameters.AddWithValue("@EscalationReason", EscalationReason);

        con.Open();
        return cmd.ExecuteNonQuery();
    }


}
