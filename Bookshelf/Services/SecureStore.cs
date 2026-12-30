using Repos.Interfaces;

namespace Bookshelf.Services
{
    /// <summary>
    /// Keystore on Android, Keychain on iOS and macOS, DPAPI on Windows.
    /// </summary>
    public class SecureStore : ISecureStore
    {
        private string lastError;

        public async Task<string> GetAsync(string key)
        {
            try { return await SecureStorage.Default.GetAsync(key); }
            catch (Exception ex) { Log(ex); throw; }
        }

        public async Task SetAsync(string key, string value)
        {
            try { await SecureStorage.Default.SetAsync(key, value); }
            catch (Exception ex) { Log(ex); throw; }
        }

        public void Remove(string key)
        {
            try { SecureStorage.Default.Remove(key); }
            catch (Exception ex) { Log(ex); throw; }
        }

        /// <summary>
        /// Used in every request: the same error is logged only once.
        /// </summary>
        private void Log(Exception ex)
        {
            if (ex.Message == lastError)
                return;

            lastError = ex.Message;
            App.WriteCrashLog(nameof(SecureStore), ex.ToString());
        }
    }
}
