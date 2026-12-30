using Bookshelf.Services.Sync;
using Services.Books.Historic.Interfaces;
using Services.Books.Interfaces;

namespace Bookshelf.ViewModels
{
    public partial class HistoricVM(IBookHistoricService bookHistoricService, IBookService bookService, ISyncService syncService)
        : HistoricVMBase(bookHistoricService, bookService, syncService)
    {
        protected override int? BookId => null;
    }
}
