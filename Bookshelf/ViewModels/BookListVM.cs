using CommunityToolkit.Mvvm.Input;
using Models.Books;
using Services.Books.Interfaces;
using Services.Utils;
using System.Collections.ObjectModel;

namespace Bookshelf.ViewModels
{
    public partial class BookListVM(IBookService _booksServices) : ViewModelBase, IQueryAttributable
    {
        private const int PageSize = 10;

        private const int SearchDelay = 400;

        #region Vars

        public ObservableCollection<UIBookItem> BooksList { get; } = [];

        string pageTitle;

        public string PageTitle { get => pageTitle; set => SetProperty(ref pageTitle, value); }

        string emptyMessage;

        /// <summary>
        /// shown when the list has no books. Null while it was not loaded yet
        /// </summary>
        public string EmptyMessage { get => emptyMessage; set => SetProperty(ref emptyMessage, value); }

        string searchTitle;

        public string SearchTitle
        {
            get => searchTitle;
            set
            {
                if (SetProperty(ref searchTitle, value))
                    _ = SearchAsync();
            }
        }

        private int? SituationIndex { get; set; }

        /// <summary>
        /// ids of all the books of the list. The pages are taken from it
        /// </summary>
        private List<int> bookIds = [];

        /// <summary>
        /// how many of the bookIds were already loaded
        /// </summary>
        private int loadedCount;

        private bool hasAppeared;

        /// <summary>
        /// identify the last load and the last search: the result of an older one is discarded
        /// </summary>
        private int loadVersion, searchVersion;

        #endregion

        public void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            int situation = SituationIndex ?? 0;

            if (query != null && query.TryGetValue("Situation", out object outValue))
                situation = Convert.ToInt32(outValue);

            bool changed = situation != (SituationIndex ?? 0);
            SituationIndex = situation;

            //normally the page has not appeared yet, and Appearing loads the list
            if (hasAppeared && changed)
                _ = LoadAsync(restart: true);
        }

        [RelayCommand]
        private Task Appearing()
        {
            hasAppeared = true;
            ClearWhenSignedOut();

            //when returning from another page, keeps what was already loaded
            _ = LoadAsync(restart: false);

            return Task.CompletedTask;
        }

        protected override void ClearAccountData()
        {
            //discards what is being loaded
            loadVersion++;
            searchVersion++;
            IsBusy = false;

            bookIds = [];
            loadedCount = 0;
            BooksList.Clear();
            EmptyMessage = null;

            searchTitle = null;
            OnPropertyChanged(nameof(SearchTitle));
        }

        /// <summary>
        /// waits for the user to stop typing
        /// </summary>
        private async Task SearchAsync()
        {
            int version = ++searchVersion;

            await Task.Delay(SearchDelay);

            if (version == searchVersion)
                await LoadAsync(restart: true);
        }

        /// <summary>
        /// Loads the list from the beginning.
        /// </summary>
        /// <param name="restart">true goes back to the first page; false refreshes all the loaded books</param>
        private Task LoadAsync(bool restart)
        {
            int count = restart ? PageSize : Math.Max(PageSize, loadedCount);
            int situation = SituationIndex ?? 0;
            string search = SearchTitle;

            PageTitle = GetTitle(situation);

            return RunLoadAsync(async (uid, isCurrent) =>
            {
                //SQLite has no real async reading: without Task.Run it would block the screen
                var (ids, items) = await Task.Run(async () =>
                {
                    List<int> ids = await _booksServices.GetListIdsAsync(uid, situation, search);
                    return (ids, await _booksServices.GetListItemsAsync(uid, ids.GetRange(0, Math.Min(count, ids.Count))));
                });

                if (!isCurrent())
                    return;

                bookIds = ids;
                loadedCount = Math.Min(count, ids.Count);

                if (restart)
                    BooksList.Clear();

                BooksList.UpdateTo(items);

                EmptyMessage = string.IsNullOrWhiteSpace(search) ? "Nenhum livro nesta lista" : "Nenhum livro encontrado";
            });
        }

        [RelayCommand]
        private Task LoadMore()
        {
            if (IsBusy || loadedCount >= bookIds.Count)
                return Task.CompletedTask;

            return RunLoadAsync(async (uid, isCurrent) =>
            {
                bool added = false;

                //a page can come empty if its books were deleted after the list was loaded
                while (!added && loadedCount < bookIds.Count)
                {
                    List<int> ids = bookIds.GetRange(loadedCount, Math.Min(PageSize, bookIds.Count - loadedCount));
                    List<UIBookItem> items = await Task.Run(() => _booksServices.GetListItemsAsync(uid, ids));

                    if (!isCurrent())
                        return;

                    loadedCount += ids.Count;

                    foreach (UIBookItem item in items)
                    {
                        BooksList.Add(item);
                        added = true;
                    }
                }
            });
        }

        private async Task RunLoadAsync(Func<int, Func<bool>, Task> load)
        {
            //null after sign out
            if (((App)Application.Current).Uid is not int uid)
                return;

            int version = ++loadVersion;
            bool isCurrent() => version == loadVersion;

            IsBusy = true;

            try
            {
                await load(uid, isCurrent);
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(BookListVM), ex.ToString());

                if (isCurrent())
                    await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", "Não foi possível carregar os livros", null, "Ok");
            }
            finally
            {
                if (isCurrent())
                    IsBusy = false;
            }
        }

        private static string GetTitle(int situation) => situation switch
        {
            1 => "Livros que vou ler",
            2 => "Livros que estou lendo",
            3 => "Livros lidos",
            4 => "Livros interrompidos",
            _ => "Livros",
        };
    }
}
