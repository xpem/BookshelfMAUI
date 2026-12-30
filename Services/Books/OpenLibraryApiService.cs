using ApiRepo;
using Models.Books.GoogleApi;
using Models.Books.OpenLibrary;
using Services.Utils;
using System.Text.Json;

namespace Services.Books
{
    /// <summary>
    /// BLL service for searching books via the Open Library API.
    /// Returns <see cref="UIGoogleBook"/> to remain compatible with existing ViewModels and Views.
    /// </summary>
    public static class OpenLibraryApiService
    {
        private const string CoverBaseUrl = "https://covers.openlibrary.org/b/id/{0}-M.jpg";

        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Search books by title on Open Library.
        /// </summary>
        /// <param name="search">Title to search for.</param>
        /// <param name="page">1-based page number.</param>
        /// <returns>Tuple of (list of books for UI, total number of results).</returns>
        public static async Task<(List<UIGoogleBook>, int)> GetBooks(string search, int page, CancellationToken cancellationToken = default)
        {
            Models.Responses.ApiResp apiResponse = await OpenLibraryApiRepo.GetBooksByTitleAsync(BuildQuery(search), page, cancellationToken: cancellationToken);

            if (apiResponse.Success && apiResponse.Content is not null)
                return BuildListBooksResult(apiResponse.Content);

            throw new HttpRequestException($"Open Library API error (status {apiResponse.StatusCode}). Content: {apiResponse.Content}");
        }

        /// <summary>
        /// In upper case, words as "or" and "not" would be search operators.
        /// The API refuses less than 3 characters, unless the field is given.
        /// </summary>
        public static string BuildQuery(string search)
        {
            string query = search.Trim().RemoveDiacritics().ToLowerInvariant();

            return query.Length < 3 ? $"title:{query}" : query;
        }

        public static (List<UIGoogleBook>, int) BuildListBooksResult(string json)
        {
            OpenLibrarySearchResult? result = JsonSerializer.Deserialize<OpenLibrarySearchResult>(json, _jsonOptions)
                ?? throw new Exception("Failed to deserialize Open Library response.");

            List<UIGoogleBook> list = result.Docs
                .Select(MapToUIBook)
                .ToList();

            return (list, result.NumFound);
        }

        private static UIGoogleBook MapToUIBook(OpenLibraryDoc doc)
        {
            // Key comes as "/works/OL27448W" — store only the ID part
            string id = doc.Key?.Replace("/works/", string.Empty) ?? string.Empty;

            string authors = doc.AuthorName is { Count: > 0 }
                ? string.Join("; ", doc.AuthorName)
                : string.Empty;

            // Prefer edition data (Portuguese) over work-level data (English)
            OpenLibraryEditionDoc? edition = doc.Editions?.Docs?.FirstOrDefault();

            string title = edition?.Title ?? doc.Title ?? string.Empty;

            // The subtitle of the work may be in another language than the title of the edition
            string subtitle = (edition?.Title is null ? doc.Subtitle : edition.Subtitle) ?? string.Empty;

            int? coverId = edition?.CoverId ?? doc.CoverId;
            string thumbnail = coverId.HasValue
                ? string.Format(CoverBaseUrl, coverId.Value)
                : string.Empty;

            return new UIGoogleBook
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                Authors = authors,
                PublishedDate = doc.FirstPublishYear?.ToString() ?? string.Empty,
                PageCount = doc.NumberOfPagesMedian ?? 0,
                Thumbnail = thumbnail,
                Publisher = string.Empty,
                Description = string.Empty,
                Categories = string.Empty
            };
        }
    }
}
