using Bookshelf.Services.Sync;
using Bookshelf.Views;
using Bookshelf.Views.GoogleSearch;
using CommunityToolkit.Mvvm.Input;
using Models;
using Models.DTOs;
using Services.Books.Interfaces;
using System.Windows.Input;

namespace Bookshelf.ViewModels
{
    public partial class MainVM(IBookService _booksServices, ISyncService syncService) : ViewModelBase
    {
        private bool firstSyncIsRunnig = true;

        private string illRead, reading, read, interrupted;

        private Color isSync, isConnected;

        public string IllRead { get => illRead; set { if (illRead != value) { SetProperty(ref (illRead), value); } } }

        public string Reading { get => reading; set { if (reading != value) { SetProperty(ref (reading), value); } } }

        public string Read { get => read; set { if (read != value) { SetProperty(ref (read), value); } } }

        public string Interrupted { get => interrupted; set { if (interrupted != value) { SetProperty(ref (interrupted), value); } } }

        public Color IsSync { get => isSync; set { if (value != isSync) { SetProperty(ref (isSync), value); } } }

        private double frmMainOpacity;

        public double FrmMainOpacity { get => frmMainOpacity; set { if (frmMainOpacity != value) { frmMainOpacity = value; OnPropertyChanged(nameof(FrmMainOpacity)); } } }

        private bool frmMainIsEnabled;

        public bool FrmMainIsEnabled { get => frmMainIsEnabled; set { if (value != frmMainIsEnabled) { frmMainIsEnabled = value; OnPropertyChanged(nameof(FrmMainIsEnabled)); } } }

        public Color IsConnected { get => isConnected; set { if (value != isConnected) { isConnected = value; OnPropertyChanged(nameof(IsConnected)); } } }

        private CancellationTokenSource monitorCts;

        private int Interval = 3000;

        private string lastMonitorError;

        [RelayCommand]
        private void Appearing()
        {
            if (((App)Application.Current).Uid is null)
            {
                _ = Shell.Current.GoToAsync($"{nameof(SignIn)}");
                return;
            }

            IsSync = Utils.AppColors.Inactive;

            IllRead = Reading = Read = Interrupted = "...";

            StartMonitor();
        }

        [RelayCommand]
        private void Disappearing() => StopMonitor();

        private void StartMonitor()
        {
            StopMonitor();

            FrmMainOpacity = 0.5;
            firstSyncIsRunnig = true;
            Interval = 3000;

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
            await RunSafelyAsync(GetBookshelfTotalsAsync);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(Interval, token);
                }
                catch (OperationCanceledException) { return; }

                await RunSafelyAsync(CheckSyncAsync);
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
        /// checks if the system is synchronizing.
        /// </summary>
        private async Task CheckSyncAsync()
        {
            if (!IsOn)
                IsConnected = Utils.AppColors.Danger;
            else
            {
                IsConnected = Utils.AppColors.Success;

                switch (SyncService.Synchronizing)
                {
                    case SyncStatus.Processing: IsSync = Utils.AppColors.Success; break;
                    case SyncStatus.Sleeping:

                        await GetBookshelfTotalsAsync();

                        IsSync = Utils.AppColors.Inactive;

                        //after finish first sync, enable the grid for access
                        if (firstSyncIsRunnig)
                        {
                            FrmMainOpacity = 1;
                            firstSyncIsRunnig = false;
                            FrmMainIsEnabled = false;
                        }
                        else { FrmMainIsEnabled = true; }

                        break;
                    case SyncStatus.ServerOff:
                        IsSync = Utils.AppColors.Danger;
                        break;
                    case SyncStatus.Unauthorized:
                        await ReSignAsync();
                        break;
                }
            }

            //while the first sync is not finished, checks every two seconds, then every ten
            Interval = firstSyncIsRunnig ? 2000 : 10000;
        }

        private async Task ReSignAsync()
        {
            StopMonitor();

            //finalize sync thread process
            syncService.ThreadIsRunning = false;

            syncService.Timer?.Dispose();

            //avoids navigating again on the next check
            SyncService.Synchronizing = SyncStatus.Sleeping;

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
