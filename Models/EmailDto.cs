using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GmailAiTicketAgent.Models
{
    public class EmailDto
    {
        public string MessageId { get; set; } = "";
        public string ThreadId { get; set; } = "";
        public string From { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Body { get; set; } = "";
        public DateTime ReceivedAt { get; set; }
        public bool IsReply { get; set; }
        public string RaisedBy { get; set; }
        public string FullThreadContent { get; set; }
        
    }
}
