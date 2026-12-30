using Models.Responses;
using System.Net;
using System.Text;

namespace ApiRepo
{
    /// <summary>
    /// Data access layer for the Open Library Search API.
    /// Docs: https://openlibrary.org/dev/docs/api/search
    /// </summary>
    public class OpenLibraryApiRepo
    {
        private const string BaseUrl = "https://openlibrary.org/search.json";

        /// <summary>
        /// Fields requested from the API — keeps response payload small.
        /// </summary>
        private const string Fields = "key,title,subtitle,author_name,first_publish_year,cover_i,number_of_pages_median,language,editions,editions.title,editions.subtitle,editions.cover_i";

        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(20) };

        static OpenLibraryApiRepo()
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent", "BookshelfApp (contact@bookshelfapp.com)");
        }

        /// <summary>
        /// Search books by title on Open Library.
        /// </summary>
        /// <param name="search">Title query string.</param>
        /// <param name="page">1-based page number.</param>
        /// <param name="limit">Results per page (default 10).</param>
        public static async Task<ApiResp> GetBooksByTitleAsync(string search, int page, int limit = 10, CancellationToken cancellationToken = default)
        {
            StringBuilder url = new();
            url.Append($"{BaseUrl}?q={Uri.EscapeDataString(search)}");
            url.Append($"&fields={Fields}");
            url.Append($"&page={page}");
            url.Append($"&limit={limit}");
            url.Append($"&_spellcheck_count=0");
            url.Append($"&language=por");
            //url.Append($"&has_fulltext=true");
            url.Append($"&mode=everything");

            try
            {
                HttpResponseMessage httpResponse = await _httpClient.GetAsync(url.ToString(), cancellationToken);

                return new ApiResp()
                {
                    Success = httpResponse.IsSuccessStatusCode,
                    StatusCode = (int)httpResponse.StatusCode,
                    ErrorCode = httpResponse.StatusCode == HttpStatusCode.Unauthorized ? ErrorCodeTypes.Unauthorized : ErrorCodeTypes.Unknown,
                    Content = await httpResponse.Content.ReadAsStringAsync(cancellationToken)
                };
            }
            catch { throw; }
        }
    }
}
