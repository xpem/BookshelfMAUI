using Microsoft.EntityFrameworkCore;
using Models.Books;
using Models.DTOs;
using Repos.Interfaces;

namespace Repos
{
    public class BookRepo(IDbContextFactory<BookshelfDbContext> bookshelfDbContext) : IBookRepo
    {
        public async Task<int> UpdateAsync(Book book)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.UserId == book.UserId && x.LocalId == book.LocalId)
                .ExecuteUpdateAsync(y => y
            .SetProperty(z => z.Isbn, book.Isbn)
            .SetProperty(z => z.Id, book.Id)
            .SetProperty(z => z.BookId, book.BookId)
            .SetProperty(z => z.Title, book.Title)
            .SetProperty(z => z.SubTitle, book.SubTitle)
            .SetProperty(z => z.Authors, book.Authors)
            .SetProperty(z => z.Volume, book.Volume)
            .SetProperty(z => z.Pages, book.Pages)
            .SetProperty(z => z.Year, book.Year)
            .SetProperty(z => z.Status, book.Status)
            .SetProperty(z => z.Genre, book.Genre)
            .SetProperty(z => z.Cover, book.Cover)
            .SetProperty(z => z.GoogleId, book.GoogleId)
            .SetProperty(z => z.Score, book.Score)
            .SetProperty(z => z.Comment, book.Comment)
            .SetProperty(z => z.CreatedAt, book.CreatedAt)
            .SetProperty(z => z.UpdatedAt, book.UpdatedAt)
            .SetProperty(z => z.Inactive, book.Inactive)
            .SetProperty(z => z.SyncStatus, book.SyncStatus));
        }

        public async Task<List<TotalBooksGroupedByStatus>> GetTotalBooksGroupedByStatusAsync(int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            // Counted by the database: the books are not loaded
            return await context.Book.Where(x => x.UserId == uid && !x.Inactive)
                .GroupBy(x => x.Status)
                .Select(x => new TotalBooksGroupedByStatus { Status = x.Key, Count = x.Count() })
                .ToListAsync();
        }

        public async Task<Book?> GetBookByLocalIdAsync(int uid, int localId)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.UserId == uid && x.LocalId == localId).FirstOrDefaultAsync();
        }

        //public async Task<Book?> GetBookByLocalTempIdAsync(int uid, string localTempId)
        //{
        //    using var context = bookshelfDbContext.CreateDbContext();
        //    return await context.Book.Where(x => x.UserId == uid && x.LocalTempId == localTempId).FirstOrDefaultAsync();
        //}

        public async Task<Book?> GetByTitleAsync(int uid, string title)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.UserId == uid && x.Title != null && EF.Functions.Like(x.Title, $"%{title}%")).FirstOrDefaultAsync();
        }

        public async Task<Book?> GetByIdAsync(int id)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.Id.Equals(id)).FirstOrDefaultAsync();
        }

        public async Task<Book?> GetByBookIdAsync(Guid bookId, int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.BookId == bookId && x.UserId == uid).FirstOrDefaultAsync();
        }

        public async Task<List<Book>> GetPendingPushAsync(int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book
                .Where(x => x.UserId == uid && x.SyncStatus == BookSyncStatus.Pending)
                .OrderBy(x => x.UpdatedAt)
                .ToListAsync();
        }

        public async Task<bool> HasUnsyncedAsync(int uid, int? id = null)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.AnyAsync(x => x.UserId == uid && x.SyncStatus != BookSyncStatus.Synced && (id == null || x.Id == id));
        }

        public async Task<int> CountUnsyncedAsync(int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.CountAsync(x => x.UserId == uid && x.SyncStatus != BookSyncStatus.Synced);
        }

        public async Task<int> RequeueUnsentBooksAsync(int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book
                .Where(x => x.UserId == uid && (x.SyncStatus == BookSyncStatus.Pushing
                    || (x.SyncStatus == BookSyncStatus.Synced && x.Id == null && !x.Inactive)))
                .ExecuteUpdateAsync(y => y.SetProperty(z => z.SyncStatus, BookSyncStatus.Pending));
        }

        public async Task SetSyncStatusAsync(int localId, BookSyncStatus status)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            await context.Book.Where(x => x.LocalId == localId)
                .ExecuteUpdateAsync(y => y.SetProperty(z => z.SyncStatus, status));
        }

        public async Task SetSyncedAsync(int localId, DateTime sentUpdatedAt)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            int synced = await context.Book.Where(x => x.LocalId == localId && x.UpdatedAt == sentUpdatedAt)
                .ExecuteUpdateAsync(y => y.SetProperty(z => z.SyncStatus, BookSyncStatus.Synced));

            // Changed during the request. The new date keeps the change newer than the version
            // the server has just stored, otherwise the next pull would overwrite it.
            if (synced == 0)
                await context.Book.Where(x => x.LocalId == localId)
                    .ExecuteUpdateAsync(y => y
                        .SetProperty(z => z.SyncStatus, BookSyncStatus.Pending)
                        .SetProperty(z => z.UpdatedAt, DateTime.UtcNow));
        }

        public async Task SetExternalIdAndSyncedAsync(int localId, int externalId, DateTime sentUpdatedAt)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            await context.Book.Where(x => x.LocalId == localId)
                .ExecuteUpdateAsync(y => y.SetProperty(z => z.Id, externalId));

            await SetSyncedAsync(localId, sentUpdatedAt);
        }

        //public async Task<List<Book>> GetBookByAfterUpdatedAtAsync(int uid, DateTime lastUpdate)
        //    => await bookshelfDbContext.Book.Where(x => x.UserId == uid && x.UpdatedAt > lastUpdate).ToListAsync();

        public async Task<int> CreateAsync(Book book)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            context.Book.Add(book);

            return await context.SaveChangesAsync();
        }

        public async Task<bool> CheckIfExistsWithSameTitleAsync(int uid, string title, int? localId)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return (await GetLocalIdsByTitleAsync(context, uid, title)).Any(x => x != localId);
        }

        public async Task<Book?> GetByTitleOrGoogleIdAsync(int uid, string title, string? googleId)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            // The search key identifies the book better than its title
            if (!string.IsNullOrEmpty(googleId))
            {
                Book? book = await context.Book.Where(x => x.UserId == uid && !x.Inactive && x.GoogleId == googleId).FirstOrDefaultAsync();

                if (book is not null)
                    return book;
            }

            List<int> localIds = await GetLocalIdsByTitleAsync(context, uid, title);

            if (localIds.Count == 0)
                return null;

            int localId = localIds[0];
            return await context.Book.Where(x => x.UserId == uid && x.LocalId == localId).FirstOrDefaultAsync();
        }

        /// <summary>
        /// Active books with exactly this title, ignoring case and outer spaces.
        /// Compared in memory because SQLite only ignores the case of unaccented letters.
        /// </summary>
        private static async Task<List<int>> GetLocalIdsByTitleAsync(BookshelfDbContext context, int uid, string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return [];

            string searchedTitle = title.Trim();

            var titles = await context.Book.Where(x => x.UserId == uid && !x.Inactive && x.Title != null)
                .OrderBy(x => x.LocalId).Select(x => new { x.LocalId, x.Title }).ToListAsync();

            return titles.Where(x => string.Equals(x.Title.Trim(), searchedTitle, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.LocalId).ToList();
        }

        public async Task<List<BookTitle>> GetTitlesAsync(int uid, Status? status)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.Book.Where(x => x.UserId == uid && !x.Inactive && (status == null || x.Status == status))
                .OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.LocalId)
                .Select(x => new BookTitle(x.LocalId, x.Title)).ToListAsync();
        }

        public async Task<List<Book>> GetByLocalIdsAsync(int uid, IReadOnlyCollection<int> localIds)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            Dictionary<int, Book> books = await context.Book.Where(x => x.UserId == uid && !x.Inactive && localIds.Contains(x.LocalId))
                .ToDictionaryAsync(x => x.LocalId);

            return [.. localIds.Where(books.ContainsKey).Select(x => books[x])];
        }

        public async Task<int> ExecuteInactivateBookAsync(int localId, int userId, DateTime updatedAt)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            return await context.Book.Where(x => x.UserId == userId && x.LocalId == localId).ExecuteUpdateAsync(y => y
              .SetProperty(z => z.Inactive, true)
              .SetProperty(z => z.SyncStatus, BookSyncStatus.Pending)
              .SetProperty(z => z.UpdatedAt, updatedAt));
        }

        public async Task<int> ExecuteUpdateBookStatusAsync(int localId, Status status, int score, string comment, int uid, DateTime updatedAt)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            return await context.Book.Where(x => x.UserId == uid && x.LocalId == localId).ExecuteUpdateAsync(y => y
                .SetProperty(z => z.Status, status)
                .SetProperty(z => z.Score, score)
                .SetProperty(z => z.Comment, comment)
                .SetProperty(z => z.SyncStatus, BookSyncStatus.Pending)
                .SetProperty(z => z.UpdatedAt, updatedAt));
        }
    }
}
