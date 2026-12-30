namespace Services.Books.Sync
{
    public interface IBookSyncService
    {
        Task LocalToApiSync();

        /// <summary>
        /// Receives the books changed in the server. A book that cannot be stored does not stop the others:
        /// its error is returned, and it is received again in the next cycle.
        /// </summary>
        Task<IReadOnlyList<Exception>> ApiToLocalSync(int uid, DateTime lastUpdate, CancellationToken cancellationToken = default);

        /// <summary>
        /// Pushes all pending books for a specific user to the server.
        /// Returns the errors of the books refused, which stay pending. Throws when the server cannot be reached.
        /// </summary>
        Task<IReadOnlyList<Exception>> PushPendingAsync(int uid, CancellationToken cancellationToken = default);

        /// <summary>
        /// Requeues books whose push was interrupted. Call once per app start, before the first cycle.
        /// </summary>
        Task RequeueUnsentAsync(int uid);

        /// <summary>
        /// Returns the last server-anchored timestamp used for delta-pull.
        /// </summary>
        Task<DateTime> GetLastUpdatedAtAsync();
    }
}
