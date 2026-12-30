using Microsoft.EntityFrameworkCore;
using Models.DTOs;
using Repos.Interfaces;

namespace Repos
{
    public class BookHistoricRepo(IDbContextFactory<BookshelfDbContext> bookshelfDbContext) : IBookHistoricRepo
    {
        public async Task<List<int>> GetLocalIdsAsync(int uid, int? bookId)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.BookHistoric.Where(x => x.Uid == uid && (bookId == null || x.BookId == bookId))
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
                .Select(x => x.LocalId!.Value).ToListAsync();
        }

        public async Task<List<BookHistoric>> GetByLocalIdsAsync(int uid, IReadOnlyCollection<int> localIds)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            Dictionary<int, BookHistoric> historics = await context.BookHistoric
                .Where(x => x.Uid == uid && localIds.Contains(x.LocalId!.Value))
                .Select(x => new BookHistoric
                {
                    BookId = x.BookId,
                    Id = x.Id,
                    BookHistoricItems = x.BookHistoricItems,
                    CreatedAt = x.CreatedAt,
                    LocalId = x.LocalId,
                    TypeId = x.TypeId,
                    TypeName = x.TypeName,
                    Uid = x.Uid,
                    BookTitle = context.Book.Where(y => y.UserId == uid && y.Id == x.BookId).Select(y => y.Title).FirstOrDefault() ?? x.BookTitle
                })
                .ToDictionaryAsync(x => x.LocalId!.Value);

            return [.. localIds.Where(historics.ContainsKey).Select(x => historics[x])];
        }

        public async Task<int> ExecuteAddBookHistoricAsync(BookHistoric bookHistoric, int uid)
        {
            try
            {
                using var context = bookshelfDbContext.CreateDbContext();
                if ((await context.BookHistoric.Where(x => x.Id == bookHistoric.Id).ToListAsync()).Count == 0)
                {
                    bookHistoric.Uid = uid;

                    await context.BookHistoric.AddAsync(bookHistoric);

                    if (bookHistoric.BookHistoricItems is not null)
                        foreach (BookHistoricItem _bookHistoricItem in bookHistoric.BookHistoricItems)
                        {
                            if ((await context.BookHistoricItem.Where(x => x.Id == _bookHistoricItem.Id).ToListAsync()).Count == 0)
                            {
                                _bookHistoricItem.Uid = uid;
                                await context.BookHistoricItem.AddAsync(_bookHistoricItem);
                            }
                        }

                    return await context.SaveChangesAsync();
                }
            }
            catch (Exception ex) { throw; }

            return 0;
        }
    }
}
