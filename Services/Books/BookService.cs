using Models.Books;
using Models.Responses;
using Models.DTOs;
using Services.Books.Interfaces;
using Repos.Interfaces;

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

            if (!book.BookId.HasValue || book.BookId == Guid.Empty)
                book.BookId = Guid.NewGuid();

            var bookResponse = await bookDAL.GetByTitleOrGoogleIdAsync(uid, book.Title);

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

                    if (response.Success)
                    {
                        book.Id = Convert.ToInt32(response.Content);
                        book.SyncStatus = BookSyncStatus.Synced;
                        await bookDAL.UpdateAsync(book);
                    }
                    else
                    {
                        // Mark as pending for retry
                        await bookDAL.SetSyncStatusAsync(book.LocalId, BookSyncStatus.Pending);

                        if (response.Content is not null)
                            return new ServiceResponse() { Success = false, Content = response.Content.ToString() };
                        else return new ServiceResponse() { Success = false };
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

        /// <summary>
        /// Get books situations by status
        /// </summary>
        /// <param name="status"></param>
        /// <returns></returns>
        public async Task<List<UIBookItem>> GetByStatusAsync(int uid, int page, int status, string? searchText = null)
        {
            List<UIBookItem> listBooksItens = [];
            List<Book> list;

            if (status > 0)
                list = await bookDAL.GetByStatusAsync(uid, (Status)status, page, searchText);
            else
                list = await bookDAL.GetAsync(uid, page, searchText);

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
                    Cover = book.Cover,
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

                await bookDAL.ExecuteInactivateBookAsync(localId, book.UserId);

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

                    await bookDAL.ExecuteUpdateBookStatusAsync(localId, status, score, comment, book.UserId);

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

                await bookDAL.SetSyncStatusAsync(book.LocalId, sent ? BookSyncStatus.Synced : BookSyncStatus.Pending);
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
