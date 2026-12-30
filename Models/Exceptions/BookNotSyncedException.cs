namespace Models.Exceptions
{
    /// <summary>
    /// Only this book was not sent or received: the others were.
    /// </summary>
    public class BookNotSyncedException(string? title, bool isSending, Exception innerException)
        : Exception($"Book not {(isSending ? "sent" : "received")}: {innerException.Message}", innerException)
    {
        public string? Title => title;

        public bool IsSending => isSending;
    }
}
