using Models.Books;
using Models.DTOs;

namespace Repos.Interfaces
{
    public interface IBookRepo
    {
        Task<int> CreateAsync(Book book);

        Task<int> ExecuteInactivateBookAsync(int localId, int userId, DateTime updatedAt);

        Task<int> UpdateAsync(Book book);

        Task<int> ExecuteUpdateBookStatusAsync(int localId, Status status, int score, string comment, int uid, DateTime updatedAt);

        Task<Book?> GetBookByLocalIdAsync(int uid, int localId);

        Task<Book?> GetByTitleAsync(int uid, string title);

        Task<Book?> GetByIdAsync(int id);

        Task<Book?> GetByBookIdAsync(Guid bookId, int uid);

        Task<List<TotalBooksGroupedByStatus>> GetTotalBooksGroupedByStatusAsync(int uid);

        /// <summary>
        /// Id and title of the active books, last updated first. A null status brings all of them.
        /// </summary>
        Task<List<BookTitle>> GetTitlesAsync(int uid, Status? status);

        /// <summary>
        /// Active books with these ids, in the order of the ids.
        /// </summary>
        Task<List<Book>> GetByLocalIdsAsync(int uid, IReadOnlyCollection<int> localIds);

        Task<Book?> GetByTitleOrGoogleIdAsync(int uid, string title, string? googleId = null);

        Task<bool> CheckIfExistsWithSameTitleAsync(int uid, string title, int? localId);

        Task<List<Book>> GetPendingPushAsync(int uid);

        /// <summary>
        /// If there are changes the server has not confirmed yet, in any book or only in the one with this server id.
        /// </summary>
        Task<bool> HasUnsyncedAsync(int uid, int? id = null);

        Task<int> CountUnsyncedAsync(int uid);

        /// <summary>
        /// Puts back in the push queue books left as Pushing by an app shutdown and books
        /// marked as Synced that never received a server id.
        /// </summary>
        Task<int> RequeueUnsentBooksAsync(int uid);

        Task SetSyncStatusAsync(int localId, BookSyncStatus status);

        /// <summary>
        /// Marks a book as sent. If it changed after the sent version (sentUpdatedAt), it goes
        /// back to the push queue instead, so the change made during the request is not lost.
        /// </summary>
        Task SetSyncedAsync(int localId, DateTime sentUpdatedAt);

        /// <summary>
        /// Saves the server id and marks the book as sent, with the same rule of SetSyncedAsync.
        /// </summary>
        Task SetExternalIdAndSyncedAsync(int localId, int externalId, DateTime sentUpdatedAt);
    }
}