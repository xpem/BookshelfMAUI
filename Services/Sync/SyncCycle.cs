using Models;
using Models.Exceptions;
using Services.Books.Historic.Sync;
using Services.Books.Sync;
using Services.User;
using System.Text.Json;

namespace Services.Sync
{
    public record SyncResult(SyncStatus Status, Exception? Error = null);

    /// <summary>
    /// One synchronization: receives the books, sends the pending ones and receives the historic.
    /// </summary>
    public class SyncCycle(IUserService userService, IBookSyncService bookSyncService, IBookHistoricSyncService bookHistoricSyncService)
    {
        private int? requeuedUid;

        /// <summary>
        /// Never throws: the result tells what happened.
        /// </summary>
        /// <param name="full">receives everything again, as in the first synchronization after signing in</param>
        public async Task<SyncResult> RunAsync(int uid, bool full = false, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            try
            {
                // Once per app start: books whose push was interrupted when the app was closed
                if (requeuedUid != uid)
                {
                    await bookSyncService.RequeueUnsentAsync(uid);
                    requeuedUid = uid;
                }

                List<Exception> failures = [];

                try
                {
                    DateTime lastBook = full ? DateTime.MinValue : await bookSyncService.GetLastUpdatedAtAsync();
                    failures.AddRange(await bookSyncService.ApiToLocalSync(uid, lastBook, cancellationToken));
                }
                catch (JsonException ex)
                {
                    // The server is there, but its answer is invalid: that must not stop the push
                    failures.Add(ex);
                }

                progress?.Report(0.25);

                failures.AddRange(await bookSyncService.PushPendingAsync(uid, cancellationToken));

                progress?.Report(0.5);

                DateTime lastHistoric = full ? DateTime.MinValue : await bookHistoricSyncService.GetLastCreatedAtAsync();
                await bookHistoricSyncService.ApiToLocalSync(uid, lastHistoric, cancellationToken);

                userService.UpdateLocalUserLastUpdate(uid);

                progress?.Report(1);

                return failures.Count == 0
                    ? new SyncResult(SyncStatus.Sleeping)
                    : new SyncResult(SyncStatus.Failed, new AggregateException(failures));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new SyncResult(SyncStatus.Sleeping);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new SyncResult(SyncStatus.Unauthorized, ex);
            }
            // TaskCanceledException is the timeout of the request
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException or BookshelfAPIException)
            {
                return new SyncResult(SyncStatus.ServerOff, ex);
            }
            catch (Exception ex)
            {
                return new SyncResult(SyncStatus.Failed, ex);
            }
        }
    }
}
