using Repos.Interfaces;

namespace ServiceTests.Utils
{
    internal sealed class FakeSecureStore : ISecureStore
    {
        public readonly Dictionary<string, string> Values = [];

        public bool Broken;

        public Task<string?> GetAsync(string key)
        {
            ThrowIfBroken();
            return Task.FromResult(Values.GetValueOrDefault(key));
        }

        public Task SetAsync(string key, string value)
        {
            ThrowIfBroken();
            Values[key] = value;
            return Task.CompletedTask;
        }

        public void Remove(string key)
        {
            ThrowIfBroken();
            Values.Remove(key);
        }

        private void ThrowIfBroken()
        {
            if (Broken)
                throw new InvalidOperationException("Secure storage unavailable.");
        }
    }
}
