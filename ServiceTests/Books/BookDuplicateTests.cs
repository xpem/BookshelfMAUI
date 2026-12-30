using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.DTOs;
using Models.Responses;
using Moq;
using Repos;
using Services.Books;
using Services.Books.Interfaces;

namespace ServiceTests.Books
{
    /// <summary>
    /// How an existing book is recognized when saving, against a real SQLite database.
    /// </summary>
    [TestClass]
    public class BookDuplicateTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => new(options) { VersionDbTables = null! };
        }

        private string dbPath = null!;
        private BookRepo repo = null!;
        private BookService service = null!;
        private readonly Mock<IBookApiService> api = new();

        [TestInitialize]
        public void Init()
        {
            dbPath = Path.Combine(Path.GetTempPath(), $"bookshelf-test-{Guid.NewGuid():N}.db");
            Factory factory = new(new DbContextOptionsBuilder<BookshelfDbContext>()
                .UseSqlite($"Filename={dbPath};Pooling=False")
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);

            using var db = factory.CreateDbContext();
            db.Database.EnsureCreated();

            repo = new BookRepo(factory);
            service = new BookService(api.Object, repo);
        }

        [TestCleanup]
        public void Cleanup() => File.Delete(dbPath);

        private async Task<Book> SeedAsync(string title, string? googleId = null, bool inactive = false, int uid = 1)
        {
            Book book = new() { Title = title, GoogleId = googleId, Inactive = inactive, UserId = uid, BookId = Guid.NewGuid() };
            await repo.CreateAsync(book);
            return book;
        }

        [TestMethod]
        public async Task Title_contained_in_another_is_not_a_duplicate()
        {
            await SeedAsync("Duna Messias");

            Assert.IsNull(await repo.GetByTitleOrGoogleIdAsync(1, "Duna", "OL1W"));
            Assert.IsTrue((await service.AddAsync(1, false, new Book { Title = "Duna" })).Success);

            Book duna = (await repo.GetByTitleOrGoogleIdAsync(1, "Duna", null))!;
            Assert.AreEqual("Duna", duna.Title);
            Assert.IsTrue((await service.UpdateAsync(1, false, duna)).Success);
        }

        [TestMethod]
        [DataRow("água viva")]
        [DataRow(" ÁGUA VIVA ")]
        public async Task Same_title_ignores_case_accented_letters_and_spaces(string title)
        {
            Book stored = await SeedAsync("Água Viva");

            Assert.AreEqual(stored.LocalId, (await repo.GetByTitleOrGoogleIdAsync(1, title, null))?.LocalId);
            Assert.IsFalse((await service.AddAsync(1, false, new Book { Title = title })).Success);
        }

        [TestMethod]
        [DataRow("%")]
        [DataRow("")]
        public async Task Wildcard_or_empty_title_matches_nothing(string title)
        {
            await SeedAsync("Duna");

            Assert.IsNull(await repo.GetByTitleOrGoogleIdAsync(1, title, null));
        }

        [TestMethod]
        public async Task Search_key_has_priority_over_title()
        {
            await SeedAsync("Duna");
            Book sameKey = await SeedAsync("Dune", "OL1W");

            Assert.AreEqual(sameKey.LocalId, (await repo.GetByTitleOrGoogleIdAsync(1, "Duna", "OL1W"))?.LocalId);
        }

        [TestMethod]
        public async Task Deleted_books_and_other_users_are_ignored()
        {
            await SeedAsync("Duna", "OL1W", inactive: true);
            await SeedAsync("Duna", "OL1W", uid: 2);

            Assert.IsNull(await repo.GetByTitleOrGoogleIdAsync(1, "Duna", "OL1W"));
            Assert.IsFalse(await repo.CheckIfExistsWithSameTitleAsync(1, "Duna", null));
        }

        [TestMethod]
        public async Task Another_book_with_the_same_title_blocks_the_update()
        {
            await SeedAsync("Duna");
            Book other = await SeedAsync("Outro");
            other.Title = "duna";

            Assert.IsFalse((await service.UpdateAsync(1, false, other)).Success);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Create_not_confirmed_by_the_server_is_saved_as_pending(bool success)
        {
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).ReturnsAsync(new ServiceResponse { Success = success, Content = null });

            Book book = new() { Title = "Duna" };
            Assert.IsTrue((await service.AddAsync(1, true, book)).Success);

            Book stored = (await repo.GetBookByLocalIdAsync(1, book.LocalId))!;
            Assert.AreEqual(BookSyncStatus.Pending, stored.SyncStatus);
            Assert.IsNull(stored.Id);
            Assert.AreNotEqual(default, stored.CreatedAt);
        }
    }
}
