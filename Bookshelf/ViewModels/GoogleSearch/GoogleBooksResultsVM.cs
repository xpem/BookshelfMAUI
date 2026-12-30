using Bookshelf.Views;
using CommunityToolkit.Mvvm.Input;
using Models.Books.GoogleApi;
using Services.Books;
using System.Collections.ObjectModel;

namespace Bookshelf.ViewModels.GoogleSearch
{
    public partial class GoogleBooksResultsVM : ViewModelBase
    {
        private readonly BookSearch bookSearch = new(OpenLibraryApiService.GetBooks);

        /// <summary>
        /// changes when the text does: what was started before no longer updates the screen
        /// </summary>
        private int searchVersion;

        string pageTitle = "Busca";

        public string PageTitle { get => pageTitle; set => SetProperty(ref pageTitle, value); }

        bool isNotConnected, isConnected;

        public bool IsNotConnected { get => isNotConnected; set => SetProperty(ref isNotConnected, value); }

        public bool IsConnected { get => isConnected; set => SetProperty(ref isConnected, value); }

        string message;

        /// <summary>
        /// what happened with the search, when there is something to tell
        /// </summary>
        public string Message
        {
            get => message;
            set
            {
                if (SetProperty(ref message, value))
                    OnPropertyChanged(nameof(HasMessage));
            }
        }

        public bool HasMessage => !string.IsNullOrEmpty(message);

        bool hasFailed;

        public bool HasFailed { get => hasFailed; set => SetProperty(ref hasFailed, value); }

        public ObservableCollection<UIGoogleBook> GoogleBooksList { get; } = [];

        string searchText;

        public string SearchText
        {
            get => searchText;
            set
            {
                if (SetProperty(ref searchText, value))
                    _ = SearchAsync();
            }
        }

        [RelayCommand]
        private void Appearing()
        {
            Connectivity.ConnectivityChanged -= OnConnectivityChanged;
            Connectivity.ConnectivityChanged += OnConnectivityChanged;

            UpdateConnection();
        }

        [RelayCommand]
        private void Disappearing() => Connectivity.ConnectivityChanged -= OnConnectivityChanged;

        private void OnConnectivityChanged(object sender, ConnectivityChangedEventArgs e)
            => MainThread.BeginInvokeOnMainThread(UpdateConnection);

        private void UpdateConnection()
        {
            IsConnected = IsOn;
            IsNotConnected = !IsOn;

            //continues the search interrupted by the lack of connection
            if (IsConnected && HasFailed)
                _ = LoadNextPageAsync();
        }

        private async Task SearchAsync()
        {
            int version = ++searchVersion;

            //cancels the previous search at once, not only after the delay
            bookSearch.Reset(null);
            IsBusy = false;

            //waits for the user to stop typing
            await Task.Delay(800);

            if (version != searchVersion)
                return;

            GoogleBooksList.Clear();
            bookSearch.Reset(SearchText);

            await LoadNextPageAsync();
        }

        [RelayCommand]
        private Task Retry() => LoadNextPageAsync();

        /// <summary>
        /// called while scrolling: after a failure, only tries again when asked
        /// </summary>
        [RelayCommand]
        private Task LoadMore() => HasFailed || IsBusy ? Task.CompletedTask : LoadNextPageAsync();

        private async Task LoadNextPageAsync()
        {
            int version = searchVersion;

            HasFailed = false;
            Message = null;

            if (!bookSearch.HasMore)
                return;

            IsBusy = true;

            try
            {
                List<UIGoogleBook> books = await bookSearch.LoadNextAsync();

                if (books is null || version != searchVersion)
                    return;

                foreach (UIGoogleBook book in books)
                    GoogleBooksList.Add(book);

                if (GoogleBooksList.Count == 0)
                    Message = "Nenhum livro encontrado. Confira se as palavras estão completas.";
            }
            catch (Exception ex)
            {
                if (version != searchVersion)
                    return;

                //without connection or a slow server are expected, and only shown
                if (ex is not (HttpRequestException or TaskCanceledException))
                    App.WriteCrashLog(nameof(GoogleBooksResultsVM), ex.ToString());

                HasFailed = true;
                Message = IsOn ? "Não foi possível buscar os livros." : "Sem conexão com a internet.";
            }
            finally
            {
                if (version == searchVersion)
                    IsBusy = false;
            }
        }

        [RelayCommand]
        private async Task CreateBook() => await Shell.Current.GoToAsync($"{nameof(AddBook)}");
    }
}
