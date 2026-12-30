using Models;

namespace Repos.Interfaces
{
    public interface ITokenRepo
    {
        /// <summary>
        /// The tokens of the user stored in the device, or null when there are none.
        /// </summary>
        Task<AuthTokens?> GetAsync();

        /// <summary>
        /// Does nothing if the user is no longer signed in.
        /// </summary>
        Task SaveAsync(AuthTokens tokens);

        /// <summary>
        /// Moves the tokens that older versions stored in the database. Never throws.
        /// </summary>
        Task MoveFromDatabaseAsync();

        Task ClearAsync();
    }
}
