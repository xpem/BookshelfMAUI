using Models;

namespace Bookshelf.Services.Sync
{
    public interface ISyncService
    {
        /// <summary>
        /// The error of the last cycle, or null when it had none.
        /// </summary>
        Exception LastError { get; }

        /// <summary>
        /// Starts the periodic synchronization. Does nothing if it is already started.
        /// </summary>
        /// <param name="immediately">false waits one interval before the first cycle</param>
        void StartThread(bool immediately = true);

        /// <summary>
        /// Stops the periodic synchronization and waits for the running cycle, so nothing else is stored or sent.
        /// </summary>
        Task StopAsync();

        /// <summary>
        /// Synchronizes now. If a cycle is already running, waits for it.
        /// </summary>
        Task<SyncStatus> ExecSyncAsync();

        /// <summary>
        /// Receives everything, after signing in. The periodic synchronization is left stopped.
        /// </summary>
        Task<SyncStatus> FirstSyncAsync(IProgress<double> progress);
    }
}
