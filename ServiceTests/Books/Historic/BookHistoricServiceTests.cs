using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.Books.Historic;
using Models.DTOs;
using Repos;
using Services.Books.Historic;

namespace ServiceTests.Books.Historic
{
    /// <summary>
    /// Order, filter and text of the historic, against a real SQLite database.
    /// </summary>
    [TestClass]
    public class BookHistoricServiceTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => new(options) { VersionDbTables = null! };
        }

        private string dbPath = null!;
        private BookRepo repo = null!;
        private BookHistoricRepo historicRepo = null!;
        private BookHistoricService service = null!;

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
            historicRepo = new BookHistoricRepo(factory);
            service = new BookHistoricService(historicRepo);
        }

        [TestCleanup]
        public void Cleanup() => File.Delete(dbPath);

        private Task SeedAsync(int id, int bookId, int typeId = 2, int uid = 1, params BookHistoricItem[] items) =>
            historicRepo.ExecuteAddBookHistoricAsync(new BookHistoric
            {
                Id = id,
                BookId = bookId,
                TypeId = typeId,
                CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0),
                BookHistoricItems = [.. items],
            }, uid);

        private static BookHistoricItem Item(int id, string? from, string? to, int fieldId = 6, string name = "Páginas") =>
            new() { Id = id, BookFieldId = fieldId, BookFieldName = name, UpdatedFrom = from, UpdatedTo = to };

        private async Task<List<UIBookHistoric>> ListAsync(int? bookId = null) =>
            await service.GetListItemsAsync(1, await service.GetListIdsAsync(1, bookId), showBookTitle: bookId is null);

        [TestMethod]
        public async Task Lists_newest_first_and_filters_by_book_and_user()
        {
            await SeedAsync(1, bookId: 5, items: Item(1, "1", "2"));
            await SeedAsync(2, bookId: 6, items: Item(2, "3", "4"));
            await SeedAsync(3, bookId: 5, items: [Item(3, "5", "6"), Item(4, "7", "8", 5, "Volume")]);
            await SeedAsync(4, bookId: 5, uid: 2, items: Item(5, "9", "9"));

            Assert.HasCount(3, await ListAsync());

            CollectionAssert.AreEqual(new[]
            {
                "<strong>P&#225;ginas</strong>: de '5' para '6';<br><strong>Volume</strong>: de '7' para '8';",
                "<strong>P&#225;ginas</strong>: de '1' para '2';",
            }, (await ListAsync(5)).ConvertAll(x => x.BookHistoricText));
        }

        [TestMethod]
        [DataRow("2", "3", "de 'Lendo' para 'Lido';")]
        [DataRow(null, "1", "para 'Vou ler';")]
        [DataRow("3", "", "de 'Lido' para vazio;")]
        [DataRow("3", null, "de 'Lido' para vazio;")]
        [DataRow("abc", "9", "de 'abc' para 'Desconhecido';")]
        public async Task Invalid_status_does_not_break_the_list(string? from, string? to, string expected)
        {
            await SeedAsync(1, 5, items: Item(1, from, to, 8, "Status"));

            Assert.AreEqual($"<strong>Status</strong>: {expected}", (await ListAsync(5)).Single().BookHistoricText);
        }

        [TestMethod]
        public async Task User_text_is_encoded()
        {
            await repo.CreateAsync(new Book { Title = "A <b> & B", Id = 5, UserId = 1 });
            await SeedAsync(1, 5, items: Item(1, null, "<3", 10, "Nota"));

            Assert.AreEqual("<strong>A &lt;b&gt; &amp; B</strong><br><br><strong>Nota</strong>: para '&lt;3';", (await ListAsync()).Single().BookHistoricText);
        }

        [TestMethod]
        public async Task Book_not_stored_here_is_shown_as_deleted()
        {
            await SeedAsync(1, 99, typeId: 1);

            Assert.AreEqual("<strong>Livro exclu&#237;do</strong><br><br>Livro Adicionado!", (await ListAsync()).Single().BookHistoricText);
        }

        [TestMethod]
        public async Task Date_is_shown_in_local_time()
        {
            await SeedAsync(1, 5);

            DateTime local = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).ToLocalTime();
            Assert.AreEqual($"Em {local:dd/MM/yyyy} às {local:H:mm}", (await ListAsync()).Single().HistoricDate);
        }

        [TestMethod]
        [DataRow(BookSyncStatus.Pending, true)]
        [DataRow(BookSyncStatus.Pushing, true)]
        [DataRow(BookSyncStatus.Synced, false)]
        public async Task Unsynced_changes_are_found_by_user_and_book(BookSyncStatus status, bool expected)
        {
            await repo.CreateAsync(new Book { Title = "Duna", Id = 5, UserId = 1, SyncStatus = status });

            Assert.AreEqual(expected, await repo.HasUnsyncedAsync(1));
            Assert.AreEqual(expected, await repo.HasUnsyncedAsync(1, 5));
            Assert.IsFalse(await repo.HasUnsyncedAsync(1, 6));
            Assert.IsFalse(await repo.HasUnsyncedAsync(2));
        }
    }
}
