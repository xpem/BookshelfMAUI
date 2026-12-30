using Bookshelf.Services.Sync;
using Services.Books.Historic.Interfaces;
using Services.Books.Interfaces;

namespace Bookshelf.ViewModels.Book
{
    public partial class BookHistoricVM(IBookHistoricService bookHistoricService, IBookService bookService, ISyncService syncService)
        : HistoricVMBase(bookHistoricService, bookService, syncService), IQueryAttributable
    {
        private int bookId;

        protected override int? BookId => bookId;

        public void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            if (query.TryGetValue("BookId", out object value))
                bookId = Convert.ToInt32(value);
        }
    }
}
