using Models.Exceptions;
using Models.DTOs;
using Services.Books.Historic.Interfaces;
using Repos;
using Repos.Interfaces;

namespace Services.Books.Historic.Sync
{
    public class BookHistoricSyncService(IBookHistoricApiServices bookHistoricApiBLL, IBookHistoricRepo bookHistoricRepo, ISyncCursorRepo syncCursorRepo) : IBookHistoricSyncService
    {
        private const int PAGEMAX = 50;

        public async Task<DateTime> GetLastCreatedAtAsync() => await syncCursorRepo.GetAsync(SyncCursorKeys.BookHistoric);

        public async Task ApiToLocalSync(int uid, DateTime lastUpdate, CancellationToken cancellationToken = default)
        {
            int page = 1;
            DateTime maxServerTs = lastUpdate;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Models.Responses.ServiceResponse respGetBookHistoricListByCreatedAt = await bookHistoricApiBLL.GetByLastCreatedAtAsync(lastUpdate, page);

                if (respGetBookHistoricListByCreatedAt.Success && respGetBookHistoricListByCreatedAt.Content is not null)
                {
                    List<BookHistoric>? bookHistoricsList = respGetBookHistoricListByCreatedAt.Content as List<BookHistoric>;

                    if (bookHistoricsList is not null)
                    {
                        foreach (BookHistoric bookHistoric in bookHistoricsList)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            await bookHistoricRepo.ExecuteAddBookHistoricAsync(bookHistoric, uid);

                            if (bookHistoric.CreatedAt > maxServerTs)
                                maxServerTs = bookHistoric.CreatedAt.Value;
                        }

                        if (bookHistoricsList.Count < PAGEMAX)
                            break;
                    }
                    else break;
                }
                else if (respGetBookHistoricListByCreatedAt.TryRefreshToken)
                    throw new UnauthorizedAccessException("Session expired and could not be refreshed.");
                else throw new BookshelfAPIException("Erro ao tentar utilizar a api do UniqueServer/bookshelf/bookHistorics: " + respGetBookHistoricListByCreatedAt?.ErrorMessage);

                page++;
            }

            // Advance only after every page was stored
            if (maxServerTs > lastUpdate)
                await syncCursorRepo.SaveAsync(SyncCursorKeys.BookHistoric, maxServerTs);
        }
    }
}
