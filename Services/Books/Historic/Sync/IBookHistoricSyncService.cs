namespace Services.Books.Historic.Sync
{
    public interface IBookHistoricSyncService
    {
        Task ApiToLocalSync(int uid, DateTime lastUpdate, CancellationToken cancellationToken = default);

        /// <summary>
        /// Returns the last server-anchored timestamp used for delta-pull.
        /// </summary>
        Task<DateTime> GetLastCreatedAtAsync();
    }
}