using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GmailAiTicketAgent.Models
{
    public class Ticket
    {
        public int TicketId { get; set; }
        public string GmailMessageId { get; set; } = "";
        public string ClientEmail { get; set; } = "";
        public string Subject { get; set; } = "";
        public DateTime CreatedOn { get; set; }
    }
}
