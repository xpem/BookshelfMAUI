namespace Repos.Interfaces
{
    /// <summary>
    /// Values encrypted by the operating system.
    /// </summary>
    public interface ISecureStore
    {
        Task<string?> GetAsync(string key);

        Task SetAsync(string key, string value);

        void Remove(string key);
    }
}
