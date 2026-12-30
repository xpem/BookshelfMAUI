using Models;
using Models.DTOs;
using Services.Books.Historic.Sync;
using Services.Books.Sync;
using Services.User;

namespace Bookshelf.Services.Sync
{
    public class SyncService(IUserService userBLL, IBookSyncService booksSyncBLL, IBookHistoricSyncService BookHistoricSyncService) : ISyncService
    {
        public static SyncStatus Synchronizing { get; set; }

        public Timer Timer { get; set; }

        //30 secs
        readonly int Interval = 30000;

        public bool ThreadIsRunning { get; set; } = false;

        private int syncInProgress;

        private bool unsentRequeued;

        private string lastError;

        public void StartThread()
        {
            if (!ThreadIsRunning)
            {
                Synchronizing = SyncStatus.Sleeping;

                Thread thread = new(SetTimer) { IsBackground = true };
                thread.Start();
            }
        }

        private void SetTimer()
        {
            if (!ThreadIsRunning)
            {
                ThreadIsRunning = true;
                SyncLocalDb(null);

                Timer = new Timer(SyncLocalDb, null, Interval, Timeout.Infinite);
            }
        }

        public async void SyncLocalDb(object state) => await ExecSyncAsync();

        public async Task ExecSyncAsync()
        {
            // Only one cycle at a time. The running cycle rearms the timer when it finishes.
            if (Interlocked.CompareExchange(ref syncInProgress, 1, 0) != 0)
                return;

            try
            {
                UserDTO user = await userBLL.GetAsync();

                if (user != null)
                {
                    Synchronizing = SyncStatus.Processing;

                    if (!unsentRequeued)
                    {
                        await booksSyncBLL.RequeueUnsentAsync(user.Id);
                        unsentRequeued = true;
                    }

                    if (Connectivity.NetworkAccess == NetworkAccess.Internet)
                    {
                        // Pull: server -> local (uses server-anchored cursor)
                        await booksSyncBLL.ApiToLocalSync(user.Id, await booksSyncBLL.GetLastUpdatedAtAsync());

                        // Push: local -> server (pending books)
                        await booksSyncBLL.PushPendingAsync(user.Id);

                        await BookHistoricSyncService.ApiToLocalSync(user.Id, await BookHistoricSyncService.GetLastCreatedAtAsync());

                        userBLL.UpdateLocalUserLastUpdate(user.Id);
                    }
                }

                Synchronizing = SyncStatus.Sleeping;
                lastError = null;
            }
            catch (UnauthorizedAccessException ex)
            {
                Synchronizing = SyncStatus.Unauthorized;
                LogError(ex);
            }
            catch (Exception ex)
            {
                // Runs from an async void timer callback: rethrowing would close the app.
                // The next cycle tries again.
                Synchronizing = SyncStatus.ServerOff;
                LogError(ex);
            }
            finally
            {
                Interlocked.Exchange(ref syncInProgress, 0);
                RearmTimer();
            }
        }

        private void RearmTimer()
        {
            if (!ThreadIsRunning)
                return;

            try
            {
                Timer?.Change(Interval, Timeout.Infinite);
            }
            catch (ObjectDisposedException) { /* signed out during the cycle */ }
        }

        /// <summary>
        /// Logs an error once, not every 30 seconds while it repeats.
        /// </summary>
        private void LogError(Exception ex)
        {
            if (ex.Message == lastError)
                return;

            lastError = ex.Message;
            App.WriteCrashLog("Sync", ex.ToString());
        }
    }
}
