namespace Services.Books.Historic.Sync
{
    public interface IBookHistoricSyncService
    {
        Task ApiToLocalSync(int uid, DateTime lastUpdate);

        /// <summary>
        /// Returns the last server-anchored timestamp used for delta-pull.
        /// </summary>
        Task<DateTime> GetLastCreatedAtAsync();
    }
}