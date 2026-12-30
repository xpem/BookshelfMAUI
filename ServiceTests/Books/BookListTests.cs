using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.Books;
using Models.DTOs;
using Moq;
using Repos;
using Services.Books;
using Services.Books.Interfaces;
using Services.Utils;
using System.Collections.ObjectModel;

namespace ServiceTests.Books
{
    /// <summary>
    /// Search, order and pages of the book list, against a real SQLite database.
    /// </summary>
    [TestClass]
    public class BookListTests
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

        private async Task<int> SeedAsync(string title, int day = 1, Status status = Status.Read, bool inactive = false, int uid = 1)
        {
            Book book = new() { Title = title, Status = status, Score = 4, Inactive = inactive, UserId = uid, UpdatedAt = new DateTime(2026, 1, day) };
            await repo.CreateAsync(book);
            return book.LocalId;
        }

        [TestMethod]
        [DataRow("Água")]
        [DataRow("água")]
        [DataRow("AGUA")]
        [DataRow(" viva ")]
        public async Task Search_ignores_case_and_accents(string search)
        {
            int id = await SeedAsync("Água Viva");
            await SeedAsync("Duna");

            CollectionAssert.AreEqual(new[] { id }, await service.GetListIdsAsync(1, 0, search));
        }

        [TestMethod]
        [DataRow("%")]
        [DataRow("_")]
        public async Task Search_has_no_wildcards(string search)
        {
            await SeedAsync("Duna");
            int id = await SeedAsync("100%_real");

            CollectionAssert.AreEqual(new[] { id }, await service.GetListIdsAsync(1, 0, search));
        }

        [TestMethod]
        public async Task List_is_filtered_and_brings_the_last_updated_first()
        {
            int old = await SeedAsync("A", day: 1);
            int sameDate1 = await SeedAsync("B", day: 2);
            int sameDate2 = await SeedAsync("C", day: 2, Status.Reading);
            await SeedAsync("Deleted", day: 3, inactive: true);
            await SeedAsync("Other user", day: 3, uid: 2);

            CollectionAssert.AreEqual(new[] { sameDate2, sameDate1, old }, await service.GetListIdsAsync(1, 0));
            CollectionAssert.AreEqual(new[] { sameDate1, old }, await service.GetListIdsAsync(1, (int)Status.Read));
        }

        [TestMethod]
        public async Task Items_keep_the_order_of_the_ids_and_skip_deleted_books()
        {
            int a = await SeedAsync("A"), b = await SeedAsync("B"), c = await SeedAsync("C");
            await service.InactivateBookAsync(1, false, b);

            List<UIBookItem> items = await service.GetListItemsAsync(1, [c, b, a]);

            CollectionAssert.AreEqual(new[] { c, a }, items.ConvertAll(x => x.Id));
            Assert.AreEqual(4, items[0].Rate);
        }

        [TestMethod]
        [DataRow(new int[0])]
        [DataRow(new[] { 1, 2, 3, 4 })]
        [DataRow(new[] { 3, 1, 2 })]
        [DataRow(new[] { 5, 4, 2, 6 })]
        public void UpdateTo_makes_the_lists_equal(int[] newIds)
        {
            ObservableCollection<UIBookItem> list = [.. new[] { 1, 2, 3, 4 }.Select(x => new UIBookItem { Id = x, Title = "old" })];

            list.UpdateTo([.. newIds.Select(x => new UIBookItem { Id = x, Title = "new" })]);

            CollectionAssert.AreEqual(newIds, list.Select(x => x.Id).ToArray());
            Assert.IsTrue(list.All(x => x.Title == "new"));
        }

        [TestMethod]
        public void UpdateTo_does_not_touch_what_did_not_change()
        {
            ObservableCollection<UIBookItem> list = [new() { Id = 1, Title = "A" }, new() { Id = 2, Title = "B" }];
            int changes = 0;
            list.CollectionChanged += (_, _) => changes++;

            list.UpdateTo([new() { Id = 1, Title = "A" }, new() { Id = 2, Title = "B2" }]);

            Assert.AreEqual(1, changes);
        }
    }
}
