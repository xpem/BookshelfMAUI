using Bookshelf.Services.Sync;
using CommunityToolkit.Mvvm.Input;
using Models;
using Models.Books.Historic;
using Services.Books.Historic.Interfaces;
using Services.Books.Interfaces;
using Services.Utils;
using System.Collections.ObjectModel;

namespace Bookshelf.ViewModels
{
    /// <summary>
    /// List of changes, of all the books or of only one, and the warning of changes not sent to the server.
    /// </summary>
    public abstract partial class HistoricVMBase(IBookHistoricService bookHistoricService, IBookService bookService, ISyncService syncService) : ViewModelBase
    {
        private const int PageSize = 10;

        /// <summary>
        /// server id of the book. Null lists all the books
        /// </summary>
        protected abstract int? BookId { get; }

        public ObservableCollection<UIBookHistoric> UIBookHistoricList { get; } = [];

        string emptyMessage;

        /// <summary>
        /// shown when there is no historic. Null while it was not loaded yet
        /// </summary>
        public string EmptyMessage { get => emptyMessage; set => SetProperty(ref emptyMessage, value); }

        bool isNotSyncUpdates;

        public bool IsNotSyncUpdates { get => isNotSyncUpdates; set => SetProperty(ref isNotSyncUpdates, value); }

        bool syncOptionIsVisible;

        public bool SyncOptionIsVisible { get => syncOptionIsVisible; set => SetProperty(ref syncOptionIsVisible, value); }

        Color syncProcessingColor;

        public Color SyncProcessingColor { get => syncProcessingColor; set => SetProperty(ref syncProcessingColor, value); }

        /// <summary>
        /// ids of all the historic of the list. The pages are taken from it
        /// </summary>
        private List<int> historicIds = [];

        private int loadedCount;

        /// <summary>
        /// identifies the last load: the result of an older one is discarded
        /// </summary>
        private int loadVersion;

        [RelayCommand]
        private Task Appearing()
        {
            SyncProcessingColor = Utils.AppColors.Inactive;
            ClearWhenSignedOut();

            //not awaited: the command must be free to run again if the page is left and reopened
            _ = LoadAsync();

            return Task.CompletedTask;
        }

        protected override void ClearAccountData()
        {
            //discards what is being loaded
            loadVersion++;
            IsBusy = false;

            historicIds = [];
            loadedCount = 0;
            UIBookHistoricList.Clear();
            EmptyMessage = null;
            IsNotSyncUpdates = SyncOptionIsVisible = false;
        }

        [RelayCommand]
        private async Task Sync()
        {
            SyncProcessingColor = Utils.AppColors.Warning;

            try
            {
                SyncStatus status = await syncService.ExecSyncAsync();

                if (status is SyncStatus.ServerOff or SyncStatus.Unauthorized)
                    await ShowAlertAsync("Não foi possível sincronizar. Tente novamente mais tarde.");
                else if (status is SyncStatus.Failed)
                    await ShowAlertAsync("Algumas alterações não puderam ser sincronizadas.");
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(GetType().Name, ex.ToString());
                await ShowAlertAsync("Não foi possível sincronizar. Tente novamente mais tarde.");
            }
            finally
            {
                SyncProcessingColor = Utils.AppColors.Inactive;
            }

            //the sync may have brought new historic
            await LoadAsync();
        }

        /// <summary>
        /// Loads the list, keeping the pages already loaded, and checks for changes not sent.
        /// </summary>
        private Task LoadAsync()
        {
            int count = Math.Max(PageSize, loadedCount);
            int? bookId = BookId;

            return RunLoadAsync(async (uid, isCurrent) =>
            {
                //SQLite has no real async reading: without Task.Run it would block the screen
                var (ids, items, hasUnsynced) = await Task.Run(async () =>
                {
                    List<int> ids = await bookHistoricService.GetListIdsAsync(uid, bookId);
                    List<UIBookHistoric> items = await GetItemsAsync(uid, ids.GetRange(0, Math.Min(count, ids.Count)));

                    return (ids, items, await bookService.HasUnsyncedAsync(uid, bookId));
                });

                if (!isCurrent())
                    return;

                historicIds = ids;
                loadedCount = Math.Min(count, ids.Count);

                UIBookHistoricList.UpdateTo(items);
                EmptyMessage = "Nenhuma alteração registrada";

                IsNotSyncUpdates = hasUnsynced;
                SyncOptionIsVisible = hasUnsynced && IsOn;
            });
        }

        [RelayCommand]
        private Task LoadMore()
        {
            if (IsBusy || loadedCount >= historicIds.Count)
                return Task.CompletedTask;

            return RunLoadAsync(async (uid, isCurrent) =>
            {
                List<int> ids = historicIds.GetRange(loadedCount, Math.Min(PageSize, historicIds.Count - loadedCount));
                List<UIBookHistoric> items = await Task.Run(() => GetItemsAsync(uid, ids));

                if (!isCurrent())
                    return;

                loadedCount += ids.Count;

                foreach (UIBookHistoric item in items)
                    UIBookHistoricList.Add(item);
            });
        }

        private Task<List<UIBookHistoric>> GetItemsAsync(int uid, List<int> ids) =>
            bookHistoricService.GetListItemsAsync(uid, ids, showBookTitle: BookId is null);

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
                App.WriteCrashLog(GetType().Name, ex.ToString());

                if (isCurrent())
                    await ShowAlertAsync("Não foi possível carregar o histórico");
            }
            finally
            {
                if (isCurrent())
                    IsBusy = false;
            }
        }

        private static Task ShowAlertAsync(string message)
            => Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", message, null, "Ok");
    }
}
