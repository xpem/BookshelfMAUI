using Models.Books.GoogleApi;

namespace Services.Books
{
    /// <summary>
    /// Pages of a book search. Starting another search cancels the previous one, whose answer is discarded.
    /// Must be used from only one thread.
    /// </summary>
    /// <param name="getPage">receives the text and the 1-based page, and returns its books and the total found</param>
    public class BookSearch(Func<string, int, CancellationToken, Task<(List<UIGoogleBook> Books, int Total)>> getPage)
    {
        private const int PageSize = 10;

        private CancellationTokenSource cancellation = new();

        private string text = "";

        private int loadedPages;

        private bool isLoading;

        public bool HasMore { get; private set; }

        /// <summary>
        /// Cancels what is being loaded and prepares the search of another text.
        /// </summary>
        public void Reset(string? newText)
        {
            cancellation.Cancel();
            cancellation = new();

            text = newText?.Trim() ?? "";
            loadedPages = 0;
            isLoading = false;
            HasMore = text.Length > 0;
        }

        /// <summary>
        /// Loads the next page. Returns null when there is nothing to show: no more pages, already loading,
        /// or another search has started. When it throws, the same page is loaded in the next call.
        /// </summary>
        public async Task<List<UIGoogleBook>?> LoadNextAsync()
        {
            if (isLoading || !HasMore)
                return null;

            isLoading = true;
            CancellationToken token = cancellation.Token;

            try
            {
                (List<UIGoogleBook> books, int total) = await getPage(text, loadedPages + 1, token);

                if (token.IsCancellationRequested)
                    return null;

                loadedPages++;
                HasMore = books.Count > 0 && loadedPages * PageSize < total;

                return books;
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                return null;
            }
            finally
            {
                // After a reset, another search owns this state
                if (!token.IsCancellationRequested)
                    isLoading = false;
            }
        }
    }
}
