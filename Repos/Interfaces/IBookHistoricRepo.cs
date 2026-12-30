using Models.DTOs;

namespace Repos.Interfaces
{
    public interface IBookHistoricRepo
    {
        Task<int> ExecuteAddBookHistoricAsync(BookHistoric bookHistoric, int uid);

        /// <summary>
        /// Local ids of the historic, newest first. A null bookId (server id of the book) brings all the books.
        /// </summary>
        Task<List<int>> GetLocalIdsAsync(int uid, int? bookId);

        /// <summary>
        /// Historic with these local ids, in the order of the ids, with the items and the current book title.
        /// </summary>
        Task<List<BookHistoric>> GetByLocalIdsAsync(int uid, IReadOnlyCollection<int> localIds);
    }
}