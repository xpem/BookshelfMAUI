using Bookshelf.Services.Sync;
using Bookshelf.Views;
using Bookshelf.Views.GoogleSearch;
using CommunityToolkit.Mvvm.Input;
using Models;
using Models.DTOs;
using Services.Books.Interfaces;
using Services.Sync;
using Services.User;

namespace Bookshelf.ViewModels
{
    public partial class MainVM(IBookService _booksServices, ISyncService syncService, IUserService userService) : ViewModelBase
    {
        private string illRead, reading, read, interrupted;

        private Color isSync, isConnected;

        public string IllRead { get => illRead; set { if (illRead != value) { SetProperty(ref (illRead), value); } } }

        public string Reading { get => reading; set { if (reading != value) { SetProperty(ref (reading), value); } } }

        public string Read { get => read; set { if (read != value) { SetProperty(ref (read), value); } } }

        public string Interrupted { get => interrupted; set { if (interrupted != value) { SetProperty(ref (interrupted), value); } } }

        public Color IsSync { get => isSync; set { if (value != isSync) { SetProperty(ref (isSync), value); } } }

        private string syncText;

        /// <summary>
        /// the state of the synchronization, in words
        /// </summary>
        public string SyncText { get => syncText; set => SetProperty(ref syncText, value); }

        public Color IsConnected { get => isConnected; set { if (value != isConnected) { isConnected = value; OnPropertyChanged(nameof(IsConnected)); } } }

        private CancellationTokenSource monitorCts;

        private string lastMonitorError;

        [RelayCommand]
        private void Appearing()
        {
            if (((App)Application.Current).Uid is null)
            {
                _ = Shell.Current.GoToAsync($"{nameof(SignIn)}");
                return;
            }

            ClearWhenSignedOut();

            //when returning from another page, keeps the last totals until the new ones are read
            if (IllRead is null)
                ClearAccountData();

            StartMonitor();
        }

        protected override void ClearAccountData() => IllRead = Reading = Read = Interrupted = "...";

        [RelayCommand]
        private void Disappearing() => StopMonitor();

        private void StartMonitor()
        {
            StopMonitor();

            monitorCts = new CancellationTokenSource();
            _ = MonitorSyncAsync(monitorCts.Token);
        }

        private void StopMonitor()
        {
            monitorCts?.Cancel();
            monitorCts?.Dispose();
            monitorCts = null;
        }

        /// <summary>
        /// Loads the totals and checks the synchronization while the page is visible.
        /// Starts on the UI thread, so everything after each await also runs on it.
        /// </summary>
        private async Task MonitorSyncAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                await RunSafelyAsync(CheckSyncAsync);

                try
                {
                    //the end of a synchronization is shown sooner
                    await Task.Delay(SyncService.Synchronizing == SyncStatus.Processing ? 2000 : 10000, token);
                }
                catch (OperationCanceledException) { return; }
            }
        }

        /// <summary>
        /// A failure must not stop the monitor or close the app: the next check tries again.
        /// The same error is logged only once while it repeats.
        /// </summary>
        private async Task RunSafelyAsync(Func<Task> action)
        {
            try
            {
                await action();
                lastMonitorError = null;
            }
            catch (Exception ex)
            {
                if (ex.Message == lastMonitorError)
                    return;

                lastMonitorError = ex.Message;
                App.WriteCrashLog(nameof(MainVM), ex.ToString());
            }
        }

        /// <summary>
        /// updates the totals and the state of the synchronization
        /// </summary>
        private async Task CheckSyncAsync()
        {
            SyncStatus status = SyncService.Synchronizing;

            await ShowSyncStateAsync(status);

            if (status == SyncStatus.Unauthorized && IsOn)
                await ReSignAsync();
            else
                await GetBookshelfTotalsAsync();
        }

        private async Task ShowSyncStateAsync(SyncStatus status)
        {
            //null after sign out
            if (((App)Application.Current).Uid is not int uid)
                return;

            int unsynced = await Task.Run(() => _booksServices.CountUnsyncedAsync(uid));

            IsConnected = IsOn ? Utils.AppColors.Success : Utils.AppColors.Danger;

            IsSync = status switch
            {
                _ when !IsOn => Utils.AppColors.Inactive,
                SyncStatus.Processing => Utils.AppColors.Success,
                SyncStatus.Failed => Utils.AppColors.Warning,
                SyncStatus.ServerOff or SyncStatus.Unauthorized => Utils.AppColors.Danger,
                _ => Utils.AppColors.Inactive
            };

            SyncText = SyncDescription.GetShort(status, IsOn, unsynced);
        }

        /// <summary>
        /// tells what was not synchronized, and offers to try again
        /// </summary>
        [RelayCommand]
        private async Task ShowSync()
        {
            try
            {
                if (((App)Application.Current).Uid is not int uid)
                    return;

                SyncStatus status = SyncService.Synchronizing;
                bool isOnline = IsOn;
                int unsynced = await _booksServices.CountUnsyncedAsync(uid);
                UserDTO user = await userService.GetAsync();

                string details = SyncDescription.GetDetails(status, isOnline, unsynced, user?.LastUpdate ?? DateTime.MinValue, syncService.LastError);
                bool canSync = isOnline && status != SyncStatus.Processing;

                bool syncNow = await Application.Current.Windows[0].Page.DisplayAlertAsync(
                    SyncDescription.GetShort(status, isOnline, unsynced), details, canSync ? "Sincronizar agora" : null, "Fechar");

                if (!syncNow)
                    return;

                await ShowSyncStateAsync(SyncStatus.Processing);
                await ShowSyncStateAsync(await syncService.ExecSyncAsync());
                await GetBookshelfTotalsAsync();
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(MainVM), ex.ToString());
                await ShowMessageAsync("Não foi possível verificar a sincronização.");
            }
        }

        private async Task ReSignAsync()
        {
            StopMonitor();

            //also clears the status, which avoids navigating again on the next check
            await syncService.StopAsync();

            await ShowMessageAsync("Sua sessão expirou. Entre de novo para continuar: seus livros continuam neste aparelho.");

            await GoToAsync($"//{nameof(SignIn)}");
        }

        public async Task GetBookshelfTotalsAsync()
        {
            //null after sign out
            if (((App)Application.Current).Uid is not int uid)
                return;

            //the query runs off the UI thread
            Models.Books.Totals totals = await Task.Run(() => _booksServices.GetBookshelfTotalsAsync(uid));
            //
            if (totals.IllRead.ToString() != IllRead) { IllRead = totals.IllRead.ToString(); }
            if (totals.Reading.ToString() != Reading) { Reading = totals.Reading.ToString(); }
            if (totals.Read.ToString() != Read) { Read = totals.Read.ToString(); }
            if (totals.Interrupted.ToString() != Interrupted) { Interrupted = totals.Interrupted.ToString(); }
            //
        }

        [RelayCommand]
        private Task GoogleSearch() => Shell.Current.GoToAsync($"{nameof(GoogleBooksResults)}");

        [RelayCommand]
        private Task ListRead() => CallBookList(3);

        [RelayCommand]
        private Task ListInterrupted() => CallBookList(4);

        [RelayCommand]
        private Task ListReading() => CallBookList(2);

        [RelayCommand]
        private Task ListIllRead() => CallBookList(1);

        //public ICommand ArchiveCommand => new Command((e) => _ = CallBookList(0));

        private Task CallBookList(int BookSituation) => GoToAsync($"{nameof(BookList)}?Situation={BookSituation}");// await Shell.Current.GoToAsync($"{nameof(BookList)}?Situation={BookSituation}", true);

        private static Task GoToAsync(string state) => Shell.Current.GoToAsync(state, true);
    }
}
