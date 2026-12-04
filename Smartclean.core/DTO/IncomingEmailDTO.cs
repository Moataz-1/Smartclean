using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Smartclean.core.DTO
{
    public class IncomingEmailDTO
    {
        public string From { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Content {  get; set; } = string.Empty;
        public DateTime ReceivedAt { get; set;}
        public bool IsAnalyzed { get; set;}
        public string? Category { get; set; }
        public string? Summery { get; set; }
    }
}
