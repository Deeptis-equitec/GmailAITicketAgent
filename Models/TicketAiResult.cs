using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GmailAiTicketAgent.Models
{
    public class TicketAiResult
    {
        public string Summary { get; set; } = "";
        public string Category { get; set; } = "General";
        public string Priority { get; set; } = "Low";
        public string IncidentType { get; set; } = "";
        public string StartTime { get; set; } = "";
        public string EndTime { get; set; } = "";
        public string Timezone { get; set; } = "";
        public string OrganizedBy { get; set; } = "";
        public string Impact { get; set; } = "";
        public string Product { get; set; } = "Unknown";
    }
}
