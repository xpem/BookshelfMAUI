using Models.Books.Historic;

namespace Services.Books.Historic.Interfaces
{
    public interface IBookHistoricService
    {
        /// <summary>
        /// Ids of the historic to list, newest first. A null bookId (server id of the book) brings all the books.
        /// </summary>
        Task<List<int>> GetListIdsAsync(int uid, int? bookId = null);

        Task<List<UIBookHistoric>> GetListItemsAsync(int uid, IReadOnlyCollection<int> localIds, bool showBookTitle);
    }
}
