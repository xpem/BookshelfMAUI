using Models.Books;
using Models.DTOs;
using Models.Responses;

namespace Services.Books.Interfaces
{
    public interface IBookService
    {
        Task<ServiceResponse> AddAsync(int uid, bool isOn, Book book);
        Task<bool> CheckIfExistsBookWithSameTitleAsync(int uid, string title, int? localId);
        Task<Book?> GetAsync(int uid, int localId);
        Task<Book?> GetbyTitleOrGoogleIdAsync(int uid, string title, string googleId);

        /// <summary>
        /// Ids of the books to list, in order. Status 0 brings all of them.
        /// The pages are taken from this list, so a sync while scrolling neither repeats nor skips books.
        /// </summary>
        Task<List<int>> GetListIdsAsync(int uid, int status, string? searchText = null);

        Task<List<UIBookItem>> GetListItemsAsync(int uid, IReadOnlyCollection<int> localIds);

        Task<Totals> GetBookshelfTotalsAsync(int uid);

        /// <summary>
        /// If there are changes not sent to the server, in any book or only in the one with this server id.
        /// </summary>
        Task<bool> HasUnsyncedAsync(int uid, int? id = null);

        /// <summary>
        /// How many books have changes not sent to the server.
        /// </summary>
        Task<int> CountUnsyncedAsync(int uid);

        Task InactivateBookAsync(int uid, bool isOn, int localId);
        Task<ServiceResponse> UpdateAsync(int uid, bool isOn, Book book);
        Task UpdateBookSituationAsync(int uid, bool isOn, int localId, Status status, int score, string comment);
    }
}
