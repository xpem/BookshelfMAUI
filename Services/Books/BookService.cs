using Models.Books;
using Models.Responses;
using Models.DTOs;
using Services.Books.Interfaces;
using Repos.Interfaces;
using Services.Utils;

namespace Services.Books
{
    public class BookService(IBookApiService booksApiBLL, IBookRepo bookDAL) : IBookService
    {
        public async Task<Totals> GetBookshelfTotalsAsync(int uid)
        {
            List<TotalBooksGroupedByStatus>? list = await bookDAL.GetTotalBooksGroupedByStatusAsync(uid);

            Totals totals = new();

            if (list is not null && list.Count > 0)
            {
                var illRead = list.FirstOrDefault(x => x.Status == Status.IllRead);
                var reading = list.FirstOrDefault(x => x.Status == Status.Reading);
                var read = list.FirstOrDefault(x => x.Status == Status.Read);
                var interrupted = list.FirstOrDefault(x => x.Status == Status.Interrupted);

                totals.IllRead = illRead is not null ? illRead.Count : 0;
                totals.Reading = reading is not null ? reading.Count : 0;
                totals.Read = read is not null ? read.Count : 0;
                totals.Interrupted = interrupted is not null ? interrupted.Count : 0;
            }
            else
            {
                totals.IllRead = totals.Reading = totals.Read = totals.Interrupted = 0;
            }

            return totals;
        }

        public async Task<bool> HasUnsyncedAsync(int uid, int? id = null) => await bookDAL.HasUnsyncedAsync(uid, id);

        public async Task<int> CountUnsyncedAsync(int uid) => await bookDAL.CountUnsyncedAsync(uid);

        public async Task<Book?> GetAsync(int uid, int localId) => await bookDAL.GetBookByLocalIdAsync(uid, localId);

        public async Task<ServiceResponse> UpdateAsync(int uid, bool isOn, Book book)
        {
            if (!await CheckIfExistsBookWithSameTitleAsync(uid, book.Title, book.LocalId))
            {
                book.UpdatedAt = DateTime.UtcNow;
                book.UserId = uid;

                // The edit form does not carry these fields: keep the stored values
                Book? storedBook = await bookDAL.GetBookByLocalIdAsync(uid, book.LocalId);

                if (storedBook is not null)
                {
                    book.Id ??= storedBook.Id;
                    book.BookId ??= storedBook.BookId;

                    if (book.CreatedAt == default)
                        book.CreatedAt = storedBook.CreatedAt;
                }

                // Saved as not sent, so the change survives a failed request
                book.SyncStatus = BookSyncStatus.Pending;

                await bookDAL.UpdateAsync(book);

                //
                _ = ApiUpdateBook(book, isOn);

                return new ServiceResponse() { Success = true };
            }
            else return new ServiceResponse() { Success = false, Content = "Livro com este título já cadastrado." };
        }

        public async Task<ServiceResponse> AddAsync(int uid, bool isOn, Book book)
        {
            book.UpdatedAt = DateTime.UtcNow;
            book.UserId = uid;

            if (book.CreatedAt == default)
                book.CreatedAt = book.UpdatedAt;

            if (!book.BookId.HasValue || book.BookId == Guid.Empty)
                book.BookId = Guid.NewGuid();

            var bookResponse = await bookDAL.GetByTitleOrGoogleIdAsync(uid, book.Title, book.GoogleId);

            if (bookResponse is null)
            {
                // Never saved as Synced before the server confirms it
                book.SyncStatus = isOn ? BookSyncStatus.Pushing : BookSyncStatus.Pending;

                await bookDAL.CreateAsync(book);

                if (isOn)
                {
                    ServiceResponse response;

                    try
                    {
                        response = await booksApiBLL.CreateAsync(book);
                    }
                    catch (Exception ex)
                    {
                        // Saved locally: the sync cycle will send it, same as when offline
                        System.Diagnostics.Debug.WriteLine($"[BookService] Create of book {book.LocalId} not sent: {ex.Message}");
                        await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);

                        return new ServiceResponse() { Success = true };
                    }

                    if (response.Success && response.Content is not null)
                    {
                        book.Id = Convert.ToInt32(response.Content);
                        await bookDAL.SetExternalIdAndSyncedAsync(book.LocalId, book.Id.Value, book.UpdatedAt);
                    }
                    else
                    {
                        // Saved locally: pending for retry, same as when the request fails
                        System.Diagnostics.Debug.WriteLine($"[BookService] Create of book {book.LocalId} refused: {response.Content}");
                        await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);
                    }
                }
                else
                {
                    await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);
                }

                return new ServiceResponse() { Success = true };
            }
            else return new ServiceResponse() { Success = false, Content = "Livro com este título já cadastrado." };
        }

        public async Task<List<int>> GetListIdsAsync(int uid, int status, string? searchText = null)
        {
            List<BookTitle> titles = await bookDAL.GetTitlesAsync(uid, status > 0 ? (Status)status : null);

            // Filtered in memory because SQLite does not ignore accents, nor the case of accented letters
            if (!string.IsNullOrWhiteSpace(searchText))
            {
                string search = searchText.Trim().RemoveDiacritics();
                titles = titles.FindAll(x => x.Title is not null
                    && x.Title.RemoveDiacritics().Contains(search, StringComparison.OrdinalIgnoreCase));
            }

            return titles.ConvertAll(x => x.LocalId);
        }

        public async Task<List<UIBookItem>> GetListItemsAsync(int uid, IReadOnlyCollection<int> localIds)
        {
            List<UIBookItem> listBooksItens = [];
            List<Book> list = await bookDAL.GetByLocalIdsAsync(uid, localIds);

            string SubtitleAndVol;

            foreach (Book book in list)
            {
                SubtitleAndVol = "";

                if (!string.IsNullOrEmpty(book.SubTitle))
                    SubtitleAndVol = book.SubTitle;

                if (!string.IsNullOrEmpty(book.SubTitle) && book.Volume != null)
                    SubtitleAndVol += "; ";

                if (book.Volume != null)
                    SubtitleAndVol += "Vol.: " + book.Volume;

                UIBookItem bookItem = new()
                {
                    Id = book.LocalId,
                    Title = book.Title,
                    Authors = book.Authors,// + "; Ano: " + book.Year,
                    Pages = book.Pages.ToString(),
                    SubtitleAndVol = SubtitleAndVol,
                    Cover = book.Cover.ToSecureUrl(),
                };

                if (book.Status is not null && (Status)book.Status == Status.Read)                
                    bookItem.Rate = book.Score > 0 ? book.Score.Value : 0;                

                listBooksItens.Add(bookItem);
            }

            return listBooksItens;
        }

        public async Task InactivateBookAsync(int uid, bool isOn, int localId)
        {
            Book? book = await GetAsync(uid, localId);

            if (book is not null)
            {
                book.UpdatedAt = DateTime.UtcNow;
                book.UserId = uid;
                book.Inactive = true;

                await bookDAL.ExecuteInactivateBookAsync(localId, book.UserId, book.UpdatedAt);

                _ = ApiUpdateBook(book, isOn);
            }
        }

        public async Task UpdateBookSituationAsync(int uid, bool isOn, int localId, Status status, int score, string comment)
        {
            try
            {
                Book? book = await GetAsync(uid, localId);

                if (book is not null)
                {
                    book.UpdatedAt = DateTime.UtcNow;
                    book.Status = status;
                    book.Score = score;
                    book.Comment = comment;
                    book.UserId = uid;

                    await bookDAL.ExecuteUpdateBookStatusAsync(localId, status, score, comment, book.UserId, book.UpdatedAt);

                    _ = ApiUpdateBook(book, isOn);
                }
            }
            catch (Exception ex) { throw ex; }
        }

        private async Task ApiUpdateBook(Book book, bool isOn)
        {
            // Without a server id the sync cycle has to create the book first
            if (isOn && book.Id > 0)
            {
                bool sent = false;

                try
                {
                    await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pushing);

                    ServiceResponse resp = book.Inactive
                        ? await booksApiBLL.InactivateAsync(book.Id.Value)
                        : await booksApiBLL.UpdateAsync(book);

                    sent = resp.Success;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[BookService] Update of book {book.LocalId} not sent: {ex.Message}");
                }

                if (sent)
                    await bookDAL.SetSyncedAsync(book.LocalId, book.UpdatedAt);
                else
                    await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);
            }
            else
            {
                await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);
            }
        }

        public async Task<Book?> GetbyTitleOrGoogleIdAsync(int uid, string title, string googleId)
            => await bookDAL.GetByTitleOrGoogleIdAsync(uid, title, googleId);

        public async Task<bool> CheckIfExistsBookWithSameTitleAsync(int uid, string title, int? localId)
            => await bookDAL.CheckIfExistsWithSameTitleAsync(uid, title, localId);
    }
}
