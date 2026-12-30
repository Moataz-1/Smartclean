namespace Smartclean.Contracts.DTO
{
    public class EmailDTO
    {
        public EmailDTO(string to, string from, string subject, string content)
        {
            To = to;
            From = from;
            Subject = subject;
            Content = content;
        }

        public string To { get; set; }
        public string From { get; set; }
        public string Subject { get; set; }
        public string Content { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsPlainText { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string? InReplyTo { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public byte[]? AttachmentBytes { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? AttachmentName { get; set; }
    }
}
