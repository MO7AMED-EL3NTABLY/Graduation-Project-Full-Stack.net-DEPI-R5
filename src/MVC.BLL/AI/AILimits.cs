namespace MVC.BLL.AI
{
    // Module 8 - limits for the AI chats (application values, not database values)
    // The hourly request limits (20 / 30) live in the PL rate limiter (Design Doc §4.4)
    public static class AILimits
    {
        public const int MaxMessageLength = 1000;      // One patient message
        public const int MaxHistoryMessages = 20;      // Only the last 20 messages of the temporary chat are sent back to the model
        public const int MaxHistoryMessageLength = 6000; // One earlier message (AI replies can be long)
        public const int MaxReportCharacters = 15000;  // Report text sent to the model (keeps the request under the token limit)
        public const int MaxReportsListed = 20;        // Reports shown in the side list of the AI page

        // Design Doc §11.4: the first sentence of every Emergency Assistant reply - added by the code, never by the model
        public const string EmergencyFirstSentence = "اتصل بالإسعاف 123.";
    }
}
