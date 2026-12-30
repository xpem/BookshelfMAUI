using ApiRepo;
using ApiRepo.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.DTOs;
using Models.Responses;
using Moq;
using Repos;
using Repos.Interfaces;
using Services;
using Services.Books;
using Services.Books.Historic.Interfaces;
using Services.Books.Historic.Sync;
using Services.Books.Interfaces;
using Services.Books.Sync;

namespace ServiceTests.Books.Sync
{
    /// <summary>
    /// Failure scenarios of the synchronization, against a real SQLite database and a fake API.
    /// </summary>
    [TestClass]
    public class SyncReliabilityTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => new(options) { VersionDbTables = null! };
        }

        private string dbPath = null!;
        private Factory factory = null!;
        private BookRepo bookRepo = null!;
        private SyncCursorRepo cursorRepo = null!;
        private readonly Mock<IBookApiService> api = new();

        [TestInitialize]
        public void Init()
        {
            dbPath = Path.Combine(Path.GetTempPath(), $"bookshelf-test-{Guid.NewGuid():N}.db");
            factory = new Factory(new DbContextOptionsBuilder<BookshelfDbContext>()
                .UseSqlite($"Filename={dbPath};Pooling=False")
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);

            using var db = factory.CreateDbContext();
            db.Database.EnsureCreated();

            bookRepo = new BookRepo(factory);
            cursorRepo = new SyncCursorRepo(factory);
        }

        [TestCleanup]
        public void Cleanup() => File.Delete(dbPath);

        private BookSyncService Sync() => new(api.Object, bookRepo, cursorRepo);

        private BookService Service() => new(api.Object, bookRepo);

        private async Task<Book> SeedAsync(BookSyncStatus status, int? id = 10, bool inactive = false)
        {
            Book book = new()
            {
                Title = $"Book {Guid.NewGuid()}",
                UserId = 1,
                Id = id,
                BookId = Guid.NewGuid(),
                CreatedAt = new DateTime(2026, 1, 1),
                UpdatedAt = new DateTime(2026, 1, 1),
                SyncStatus = status,
                Inactive = inactive,
            };
            await bookRepo.CreateAsync(book);
            return book;
        }

        private async Task<Book> ReloadAsync(Book book) => (await bookRepo.GetBookByLocalIdAsync(1, book.LocalId))!;

        [TestMethod]
        public async Task Add_WhenApiThrows_StaysPending()
        {
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).ThrowsAsync(new TaskCanceledException());
            Book book = new() { Title = "New" };

            ServiceResponse resp = await Service().AddAsync(1, true, book);

            Assert.IsTrue(resp.Success);
            Assert.AreEqual(BookSyncStatus.Pending, (await ReloadAsync(book)).SyncStatus);
        }

        [TestMethod]
        public async Task Update_WhenApiThrows_StaysPending_AndKeepsStoredFields()
        {
            Book stored = await SeedAsync(BookSyncStatus.Synced);
            api.Setup(x => x.UpdateAsync(It.IsAny<Book>())).ThrowsAsync(new HttpRequestException());

            await Service().UpdateAsync(1, true, new Book { Title = "Edited", LocalId = stored.LocalId });

            Book result = await ReloadAsync(stored);
            Assert.AreEqual("Edited", result.Title);
            Assert.AreEqual(BookSyncStatus.Pending, result.SyncStatus);
            Assert.AreEqual(stored.BookId, result.BookId);
            Assert.AreEqual(stored.Id, result.Id);
            Assert.AreEqual(stored.CreatedAt, result.CreatedAt);
        }

        [TestMethod]
        public async Task Inactivate_Online_UsesDeleteEndpoint()
        {
            Book book = await SeedAsync(BookSyncStatus.Synced);
            api.Setup(x => x.InactivateAsync(10)).ReturnsAsync(new ServiceResponse { Success = true });

            await Service().InactivateBookAsync(1, true, book.LocalId);

            Book result = await ReloadAsync(book);
            Assert.IsTrue(result.Inactive);
            Assert.AreEqual(BookSyncStatus.Synced, result.SyncStatus);
            api.Verify(x => x.InactivateAsync(10), Times.Once());
            api.Verify(x => x.UpdateAsync(It.IsAny<Book>()), Times.Never());
        }

        [TestMethod]
        public async Task Inactivate_Offline_IsSentByNextPush()
        {
            Book book = await SeedAsync(BookSyncStatus.Synced);
            await Service().InactivateBookAsync(1, false, book.LocalId);
            Assert.AreEqual(BookSyncStatus.Pending, (await ReloadAsync(book)).SyncStatus);

            api.SetupSequence(x => x.InactivateAsync(10))
                .ReturnsAsync(new ServiceResponse { Success = false })
                .ReturnsAsync(new ServiceResponse { Success = true });

            await Sync().PushPendingAsync(1);
            Assert.AreEqual(BookSyncStatus.Pending, (await ReloadAsync(book)).SyncStatus);

            await Sync().PushPendingAsync(1);
            Assert.AreEqual(BookSyncStatus.Synced, (await ReloadAsync(book)).SyncStatus);
        }

        [TestMethod]
        public async Task Inactivate_WhileSyncIsCreating_IsSentByNextPush()
        {
            Book book = await SeedAsync(BookSyncStatus.Pending, id: null);
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).Returns(async () =>
            {
                await Service().InactivateBookAsync(1, true, book.LocalId);
                return new ServiceResponse { Success = true, Content = 10 };
            });
            api.Setup(x => x.InactivateAsync(10)).ReturnsAsync(new ServiceResponse { Success = true });

            await Sync().PushPendingAsync(1);

            Book result = await ReloadAsync(book);
            Assert.IsTrue(result.Inactive);
            Assert.AreEqual(10, result.Id);
            Assert.AreEqual(BookSyncStatus.Pending, result.SyncStatus);

            await Sync().PushPendingAsync(1);

            api.Verify(x => x.InactivateAsync(10), Times.Once());
            Assert.AreEqual(BookSyncStatus.Synced, (await ReloadAsync(book)).SyncStatus);
        }

        [TestMethod]
        public async Task ChangeDuringPush_SurvivesThePullOfTheSentVersion()
        {
            Book book = await SeedAsync(BookSyncStatus.Pending, id: null);
            DateTime serverTs = default;
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).Returns(async () =>
            {
                await Service().InactivateBookAsync(1, false, book.LocalId);
                // The server stores the old version after the local change
                await Task.Delay(20);
                serverTs = DateTime.UtcNow;
                await Task.Delay(20);
                return new ServiceResponse { Success = true, Content = 10 };
            });

            await Sync().PushPendingAsync(1);

            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ReturnsAsync(new ServiceResponse
            {
                Success = true,
                Content = new List<Book> { new() { Title = book.Title, Id = 10, BookId = book.BookId, UpdatedAt = serverTs } }
            });
            await Sync().ApiToLocalSync(1, DateTime.MinValue);

            Book result = await ReloadAsync(book);
            Assert.IsTrue(result.Inactive);
            Assert.AreEqual(BookSyncStatus.Pending, result.SyncStatus);
        }

        [TestMethod]
        public async Task SituationChanged_WhileUpdateIsInFlight_StaysPending()
        {
            Book book = await SeedAsync(BookSyncStatus.Pending);
            api.SetupSequence(x => x.UpdateAsync(It.IsAny<Book>()))
                .Returns(async () =>
                {
                    await Service().UpdateBookSituationAsync(1, false, book.LocalId, Status.Read, 5, "Good");
                    return new ServiceResponse { Success = true };
                })
                .ReturnsAsync(new ServiceResponse { Success = true });

            await Sync().PushPendingAsync(1);

            Book result = await ReloadAsync(book);
            Assert.AreEqual(BookSyncStatus.Pending, result.SyncStatus);
            Assert.AreEqual(5, result.Score);

            await Sync().PushPendingAsync(1);
            Assert.AreEqual(BookSyncStatus.Synced, (await ReloadAsync(book)).SyncStatus);
        }

        [TestMethod]
        public async Task SituationChanged_Online_EndsSynced()
        {
            Book book = await SeedAsync(BookSyncStatus.Synced);
            api.Setup(x => x.UpdateAsync(It.IsAny<Book>())).ReturnsAsync(new ServiceResponse { Success = true });

            await Service().UpdateBookSituationAsync(1, true, book.LocalId, Status.Read, 4, "");

            // The request runs in the background
            for (int i = 0; i < 100 && (await ReloadAsync(book)).SyncStatus != BookSyncStatus.Synced; i++)
                await Task.Delay(20);

            Book result = await ReloadAsync(book);
            Assert.AreEqual(BookSyncStatus.Synced, result.SyncStatus);
            Assert.AreEqual(4, result.Score);
        }

        [TestMethod]
        public async Task Requeue_RecoversInterruptedAndNeverSentBooks()
        {
            Book pushing = await SeedAsync(BookSyncStatus.Pushing, 1);
            Book neverSent = await SeedAsync(BookSyncStatus.Synced, null);
            Book synced = await SeedAsync(BookSyncStatus.Synced, 2);

            await Sync().RequeueUnsentAsync(1);

            Assert.AreEqual(BookSyncStatus.Pending, (await ReloadAsync(pushing)).SyncStatus);
            Assert.AreEqual(BookSyncStatus.Pending, (await ReloadAsync(neverSent)).SyncStatus);
            Assert.AreEqual(BookSyncStatus.Synced, (await ReloadAsync(synced)).SyncStatus);
        }

        [TestMethod]
        public async Task Pull_SavesServerCursor_AndCleanDatabaseResetsIt()
        {
            DateTime serverTs = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
            api.Setup(x => x.GetByLastUpdateAsync(DateTime.MinValue, 1)).ReturnsAsync(new ServiceResponse
            {
                Success = true,
                Content = new List<Book> { new() { Title = "Remote", Id = 5, BookId = Guid.NewGuid(), UpdatedAt = serverTs } }
            });

            await Sync().ApiToLocalSync(1, DateTime.MinValue);
            Assert.AreEqual(serverTs, await Sync().GetLastUpdatedAtAsync());

            await new BuildDbService(factory, new TokenRepo(new ServiceTests.Utils.FakeSecureStore(), factory)).CleanLocalDatabase();
            Assert.AreEqual(DateTime.MinValue, await Sync().GetLastUpdatedAtAsync());
        }

        [TestMethod]
        public async Task Pull_WhenSessionExpired_ThrowsUnauthorized()
        {
            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1))
                .ReturnsAsync(new ServiceResponse { Success = false, TryRefreshToken = true });

            await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Sync().ApiToLocalSync(1, DateTime.MinValue));
        }

        [TestMethod]
        public async Task HistoricPull_SavesCursor_OnlyWhenAllPagesSucceed()
        {
            DateTime serverTs = new(2026, 5, 1, 15, 0, 0, DateTimeKind.Utc);
            List<BookHistoric> page1 = [.. Enumerable.Range(1, 50).Select(i => new BookHistoric { Id = i, BookId = 1, CreatedAt = serverTs })];
            Mock<IBookHistoricApiServices> historicApi = new();
            historicApi.Setup(x => x.GetByLastCreatedAtAsync(DateTime.MinValue, 1)).ReturnsAsync(new ServiceResponse { Success = true, Content = page1 });
            historicApi.SetupSequence(x => x.GetByLastCreatedAtAsync(DateTime.MinValue, 2))
                .ThrowsAsync(new TaskCanceledException())
                .ReturnsAsync(new ServiceResponse { Success = true, Content = new List<BookHistoric>() });

            BookHistoricSyncService sync = new(historicApi.Object, new Mock<IBookHistoricRepo>().Object, cursorRepo);

            await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => sync.ApiToLocalSync(1, DateTime.MinValue));
            Assert.AreEqual(DateTime.MinValue, await sync.GetLastCreatedAtAsync());

            await sync.ApiToLocalSync(1, DateTime.MinValue);
            Assert.AreEqual(serverTs, await sync.GetLastCreatedAtAsync());
        }

        [TestMethod]
        public async Task HistoricRequest_Uses24HourClock()
        {
            Mock<IHttpClientFunctions> http = new();

            await new BookHistoricApiRepo(http.Object).GetByLastCreatedAtAsync(new DateTime(2026, 5, 1, 14, 30, 0), 1);

            http.Verify(x => x.AuthRequestAsync(RequestsTypes.Get, It.Is<string>(u => u.Contains("2026-05-01T14:30:00.000")), null), Times.Once());
        }
    }
}
