using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models;
using Models.DTOs;
using Repos;
using Services;
using ServiceTests.Utils;
using System.Text;

namespace ServiceTests.User
{
    /// <summary>
    /// The tokens leave the database without signing anyone out, against a real SQLite database.
    /// </summary>
    [TestClass]
    public class TokenRepoTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => (BookshelfDbContext)Activator.CreateInstance(typeof(BookshelfDbContext), options)!;
        }

        private const string OldToken = "OLD-TOKEN-IN-PLAIN-TEXT";
        private const string OldRefresh = "OLD-REFRESH-IN-PLAIN-TEXT";

        private string dbPath = null!;
        private Factory factory = null!;
        private readonly FakeSecureStore store = new();
        private TokenRepo tokens = null!;

        [TestInitialize]
        public void Init()
        {
            dbPath = Path.Combine(Path.GetTempPath(), $"bookshelf-test-{Guid.NewGuid():N}.db");
            factory = new(new DbContextOptionsBuilder<BookshelfDbContext>()
                .UseSqlite($"Filename={dbPath};Pooling=False")
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);
            tokens = new TokenRepo(store, factory);

            // As the previous version of the app left it
            using var db = factory.CreateDbContext();
            db.Database.EnsureCreated();
            db.VersionDbTables.Add(new VersionDbTables { Id = 0, VERSION = 21 });
            db.User.Add(new UserDTO { Id = 1, Name = "Ana", Token = OldToken, RefreshToken = OldRefresh });
            db.SaveChanges();
        }

        [TestCleanup]
        public void Cleanup()
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" })
                File.Delete(dbPath + suffix);
        }

        private UserDTO StoredUser()
        {
            using var db = factory.CreateDbContext();
            return db.User.Single();
        }

        private bool FileContains(string text) => new[] { "", "-wal" }
            .Where(x => File.Exists(dbPath + x))
            .Any(x => Encoding.Latin1.GetString(File.ReadAllBytes(dbPath + x)).Contains(text));

        [TestMethod]
        public async Task Opening_the_app_moves_the_tokens_and_keeps_the_user_signed_in()
        {
            Assert.IsTrue(FileContains(OldToken));

            await new BuildDbService(factory, tokens).Init();

            Assert.AreEqual("Ana", StoredUser().Name);
            Assert.AreEqual(new AuthTokens(1, OldToken, OldRefresh), await tokens.GetAsync());
            Assert.IsFalse(FileContains(OldToken));
            Assert.IsFalse(FileContains(OldRefresh));
        }

        [TestMethod]
        public async Task Without_secure_storage_the_user_stays_signed_in_and_is_moved_later()
        {
            store.Broken = true;
            await new BuildDbService(factory, tokens).Init();
            Assert.AreEqual(OldToken, (await tokens.GetAsync())!.Token);

            await tokens.SaveAsync(new AuthTokens(1, "new", "new refresh"));
            Assert.AreEqual("new", StoredUser().Token);

            store.Broken = false;
            Assert.AreEqual(new AuthTokens(1, "new", "new refresh"), await tokens.GetAsync());
            Assert.IsNull(StoredUser().Token);
            Assert.HasCount(1, store.Values);
        }

        [TestMethod]
        public async Task Token_saved_while_moving_is_not_lost()
        {
            await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
            {
                if (i == 10) await tokens.SaveAsync(new AuthTokens(1, "new", "new refresh"));
                else await tokens.GetAsync();
            })));

            Assert.AreEqual("new", (await tokens.GetAsync())!.Token);
        }

        [TestMethod]
        public async Task Signing_out_and_in_with_another_account_uses_only_its_tokens()
        {
            UserRepo users = new(factory, tokens);
            await tokens.GetAsync();

            await new BuildDbService(factory, tokens).CleanLocalDatabase();
            Assert.IsEmpty(store.Values);
            Assert.IsNull(await tokens.GetAsync());

            // A refresh that ends after signing out stores nothing
            await tokens.SaveAsync(new AuthTokens(1, "late", "late"));
            Assert.IsEmpty(store.Values);

            await users.CreateAsync(new UserDTO { Id = 2, Token = "second", RefreshToken = "second refresh" });
            Assert.AreEqual(new AuthTokens(2, "second", "second refresh"), await tokens.GetAsync());
            Assert.IsNull(StoredUser().Token);

            await users.UpdateAsync(new UserDTO { Id = 2, Name = "Bia", Token = "third", RefreshToken = "third refresh" });
            Assert.AreEqual("third", (await tokens.GetAsync())!.Token);
            Assert.IsNull(StoredUser().Token);
        }

        [TestMethod]
        public async Task Tokens_left_by_another_user_are_ignored()
        {
            await tokens.GetAsync();

            using (var db = factory.CreateDbContext())
            {
                db.User.ExecuteDelete();
                db.User.Add(new UserDTO { Id = 2 });
                db.SaveChanges();
            }

            Assert.IsNull(await tokens.GetAsync());
        }
    }
}
