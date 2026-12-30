using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models;
using Models.Books;
using Models.DTOs;
using Models.Exceptions;
using Repos;
using Services.Sync;

namespace ServiceTests.Sync
{
    /// <summary>
    /// What the home page shows: the totals and the state of the synchronization.
    /// </summary>
    [TestClass]
    public class HomeTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => new(options) { VersionDbTables = null! };
        }

        [TestMethod]
        public async Task Totals_count_only_the_active_books_of_the_user()
        {
            string dbPath = Path.Combine(Path.GetTempPath(), $"bookshelf-test-{Guid.NewGuid():N}.db");

            try
            {
                Factory factory = new(new DbContextOptionsBuilder<BookshelfDbContext>()
                    .UseSqlite($"Filename={dbPath};Pooling=False")
                    .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);

                using (var db = factory.CreateDbContext())
                {
                    db.Database.EnsureCreated();

                    void Add(int uid, Status? status, bool inactive = false) =>
                        db.Book.Add(new Book { Title = "T", UserId = uid, BookId = Guid.NewGuid(), Status = status, Inactive = inactive });

                    Add(1, Status.Read);
                    Add(1, Status.Read);
                    Add(1, Status.Read, inactive: true);
                    Add(1, Status.Reading);
                    Add(1, null);
                    Add(2, Status.Read);
                    db.SaveChanges();
                }

                List<TotalBooksGroupedByStatus> totals = await new BookRepo(factory).GetTotalBooksGroupedByStatusAsync(1);

                Assert.HasCount(3, totals);
                Assert.AreEqual(2, totals.Single(x => x.Status == Status.Read).Count);
                Assert.AreEqual(1, totals.Single(x => x.Status == Status.Reading).Count);
                Assert.AreEqual(1, totals.Single(x => x.Status == null).Count);
            }
            finally
            {
                File.Delete(dbPath);
            }
        }

        [TestMethod]
        [DataRow(SyncStatus.Sleeping, true, "Sincronizado")]
        [DataRow(SyncStatus.Sleeping, true, "Alterações a enviar", 2)]
        [DataRow(SyncStatus.Failed, true, "Sincronização incompleta")]
        [DataRow(SyncStatus.ServerOff, true, "Servidor indisponível")]
        [DataRow(SyncStatus.ServerOff, false, "Sem conexão")]
        public void Short_description(SyncStatus status, bool isOnline, string expected, int unsynced = 0)
            => Assert.AreEqual(expected, SyncDescription.GetShort(status, isOnline, unsynced));

        [TestMethod]
        public void Details_name_the_books_that_failed()
        {
            List<Exception> failures = Enumerable.Range(1, 7)
                .Select(x => (Exception)new BookNotSyncedException($"Book{x}", isSending: x > 1, new Exception("{ json }"))).ToList();

            string details = SyncDescription.GetDetails(SyncStatus.Failed, true, 6, new DateTime(2026, 5, 4, 13, 2, 0), new AggregateException(failures));

            StringAssert.Contains(details, "04/05/2026 13:02");
            StringAssert.Contains(details, "não enviadas: 6");
            StringAssert.Contains(details, "Book1: não recebido");
            StringAssert.Contains(details, "Book5: não enviado");
            StringAssert.Contains(details, "E mais 2.");
            Assert.IsFalse(details.Contains("json"));
        }

        [TestMethod]
        public void Details_of_an_unexpected_error_and_of_the_first_time()
        {
            string details = SyncDescription.GetDetails(SyncStatus.Failed, true, 0, DateTime.MinValue, new InvalidOperationException("technical"));

            StringAssert.Contains(details, "Ainda não houve");
            StringAssert.Contains(details, "Ocorreu um erro");
            Assert.IsFalse(details.Contains("technical"));
        }
    }
}
