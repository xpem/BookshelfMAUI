using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Models;
using Models.DTOs;
using Repos.Interfaces;
using System.Text.Json;

namespace Repos
{
    /// <summary>
    /// Keeps the tokens encrypted by the system. The columns of the database are only used while the system
    /// cannot encrypt them, so nobody is signed out: they are moved as soon as it can.
    /// </summary>
    public class TokenRepo(ISecureStore secureStore, IDbContextFactory<BookshelfDbContext> dbContextFactory) : ITokenRepo
    {
        private const string Key = "auth_tokens";

        /// <summary>
        /// Without it, moving an old token could overwrite one just refreshed.
        /// </summary>
        private static readonly SemaphoreSlim Lock = new(1, 1);

        public Task<AuthTokens?> GetAsync() => LockedAsync(async () =>
        {
            UserDTO? user = await GetUserAsync();

            if (user is null)
                return null;

            // When present, they are newer than the encrypted ones
            if (HasTokens(user))
            {
                await MoveAsync(user);
                return new AuthTokens(user.Id, user.Token, user.RefreshToken);
            }

            string? json = await secureStore.GetAsync(Key);
            AuthTokens? tokens = json is null ? null : JsonSerializer.Deserialize<AuthTokens>(json);

            // iOS keeps the values after uninstalling: they may belong to another user
            return tokens?.Uid == user.Id ? tokens : null;
        });

        public Task SaveAsync(AuthTokens tokens) => LockedAsync(async () =>
        {
            using var context = dbContextFactory.CreateDbContext();
            var user = context.User.Where(x => x.Id == tokens.Uid);

            if (!await user.AnyAsync())
                return false;

            bool encrypted = await TryEncryptAsync(tokens);
            string? token = encrypted ? null : tokens.Token;
            string? refreshToken = encrypted ? null : tokens.RefreshToken;

            await user.ExecuteUpdateAsync(y => y
                .SetProperty(z => z.Token, token)
                .SetProperty(z => z.RefreshToken, refreshToken));

            return encrypted;
        });

        public async Task MoveFromDatabaseAsync()
        {
            try
            {
                await LockedAsync(async () => await GetUserAsync() is { } user && HasTokens(user) && await MoveAsync(user));
            }
            catch (Exception)
            {
                // Tried again when the tokens are used
            }
        }

        public Task ClearAsync() => LockedAsync(() =>
        {
            try
            {
                secureStore.Remove(Key);
                return Task.FromResult(true);
            }
            catch (Exception)
            {
                // Must not prevent signing out: without the user in the database they are never used
                return Task.FromResult(false);
            }
        });

        private static bool HasTokens(UserDTO user) => user.Token is not null || user.RefreshToken is not null;

        private async Task<UserDTO?> GetUserAsync()
        {
            using var context = dbContextFactory.CreateDbContext();
            return await context.User.AsNoTracking().FirstOrDefaultAsync();
        }

        private async Task<bool> MoveAsync(UserDTO user)
        {
            // Only erased from the database after being encrypted
            if (!await TryEncryptAsync(new AuthTokens(user.Id, user.Token, user.RefreshToken)))
                return false;

            using var context = dbContextFactory.CreateDbContext();
            await context.User.Where(x => x.Id == user.Id).ExecuteUpdateAsync(y => y
                .SetProperty(z => z.Token, (string?)null)
                .SetProperty(z => z.RefreshToken, (string?)null));

            try
            {
                // SQLite keeps the erased text in the file until it is rewritten
                await context.Database.ExecuteSqlRawAsync("VACUUM");
                await context.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)");
            }
            catch (SqliteException)
            {
                // Database in use: the columns are already empty
            }

            return true;
        }

        private async Task<bool> TryEncryptAsync(AuthTokens tokens)
        {
            try
            {
                string json = JsonSerializer.Serialize(tokens);
                await secureStore.SetAsync(Key, json);

                return await secureStore.GetAsync(Key) == json;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static async Task<T> LockedAsync<T>(Func<Task<T>> action)
        {
            await Lock.WaitAsync();

            try { return await action(); }
            finally { Lock.Release(); }
        }
    }
}
