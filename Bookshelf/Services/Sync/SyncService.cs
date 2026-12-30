using Models;
using Models.DTOs;
using Services.Sync;
using Services.User;

namespace Bookshelf.Services.Sync
{
    public class SyncService(IUserService userService, SyncCycle syncCycle) : ISyncService
    {
        public static SyncStatus Synchronizing { get; private set; } = SyncStatus.Sleeping;

        //30 secs
        private const int Interval = 30000;

        private readonly object gate = new();

        private bool started;

        private Timer timer;

        private Task<SyncStatus> runningCycle;

        private CancellationTokenSource cycleCancellation;

        private string lastError;

        public Exception LastError { get; private set; }

        public void StartThread(bool immediately = true)
        {
            lock (gate)
            {
                if (started)
                    return;

                started = true;
                timer = new Timer(OnTimer, null, immediately ? 0 : Interval, Timeout.Infinite);
                Connectivity.ConnectivityChanged += OnConnectivityChanged;
            }
        }

        public async Task StopAsync()
        {
            Task<SyncStatus> cycle;

            lock (gate)
            {
                if (started)
                {
                    started = false;
                    timer.Dispose();
                    timer = null;
                    Connectivity.ConnectivityChanged -= OnConnectivityChanged;
                }

                cycle = runningCycle;

                if (cycle is { IsCompleted: false })
                    cycleCancellation.Cancel();
            }

            if (cycle is not null)
                await cycle;

            Synchronizing = SyncStatus.Sleeping;
            lastError = null;
            LastError = null;
        }

        public Task<SyncStatus> ExecSyncAsync() => RunCycleAsync(full: false, progress: null);

        public async Task<SyncStatus> FirstSyncAsync(IProgress<double> progress)
        {
            await StopAsync();
            return await RunCycleAsync(full: true, progress);
        }

        private void OnTimer(object state)
        {
            lock (gate)
            {
                if (started)
                    _ = RunCycleAsync(full: false, progress: null);
            }
        }

        private void OnConnectivityChanged(object sender, ConnectivityChangedEventArgs e)
        {
            if (e.NetworkAccess != NetworkAccess.Internet)
                return;

            lock (gate)
                timer?.Change(0, Timeout.Infinite);
        }

        /// <summary>
        /// Only one cycle at a time: while it runs, everyone waits for the same one.
        /// </summary>
        private Task<SyncStatus> RunCycleAsync(bool full, IProgress<double> progress)
        {
            lock (gate)
            {
                if (runningCycle is { IsCompleted: false })
                    return runningCycle;

                cycleCancellation?.Dispose();
                cycleCancellation = new CancellationTokenSource();
                CancellationToken token = cycleCancellation.Token;

                return runningCycle = Task.Run(() => ExecuteCycleAsync(full, progress, token));
            }
        }

        private async Task<SyncStatus> ExecuteCycleAsync(bool full, IProgress<double> progress, CancellationToken token)
        {
            SyncResult result;

            try
            {
                UserDTO user = await userService.GetAsync();

                if (user is null)
                    result = new SyncResult(full ? SyncStatus.Unauthorized : SyncStatus.Sleeping);
                else if (Connectivity.NetworkAccess != NetworkAccess.Internet)
                    result = new SyncResult(full ? SyncStatus.ServerOff : SyncStatus.Sleeping);
                else
                {
                    Synchronizing = SyncStatus.Processing;
                    result = await syncCycle.RunAsync(user.Id, full, progress, token);
                }
            }
            catch (Exception ex)
            {
                result = new SyncResult(SyncStatus.Failed, ex);
            }

            LastError = result.Error;
            Synchronizing = result.Status;
            LogError(result.Error);

            // The next cycle is only scheduled when this one ends
            lock (gate)
                timer?.Change(Interval, Timeout.Infinite);

            return result.Status;
        }

        /// <summary>
        /// Logs an error once, not every 30 seconds while it repeats.
        /// </summary>
        private void LogError(Exception ex)
        {
            if (ex is not null && ex.Message != lastError)
                App.WriteCrashLog("Sync", ex.ToString());

            lastError = ex?.Message;
        }
    }
}
