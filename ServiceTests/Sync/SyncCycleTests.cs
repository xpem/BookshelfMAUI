using ApiRepo;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models;
using Models.DTOs;
using Models.Responses;
using Moq;
using Repos;
using Services.Books.Historic.Sync;
using Services.Books.Interfaces;
using Services.Books.Sync;
using Services.Sync;
using Services.User;
using System.Text.Json;

namespace ServiceTests.Sync
{
    /// <summary>
    /// Failures of the synchronization cycle and of the token refresh, against a real SQLite database and a fake API.
    /// </summary>
    [TestClass]
    public class SyncCycleTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbContext> options) : IDbContextFactory<BookshelfDbContext>
        {
            public BookshelfDbContext CreateDbContext() => new(options) { VersionDbTables = null! };
        }

        private sealed class FakeHttp(TokenRepo tokens, Func<string, string?, ApiResp> answer) : HttpClientFunctions(tokens)
        {
            public int Refreshes;

            protected override async Task<ApiResp> ExecuteRequestAsync(RequestsTypes requestsType, string url, string? userToken, string? jsonContent)
            {
                await Task.Delay(20);

                if (url.EndsWith("/refresh"))
                    Interlocked.Increment(ref Refreshes);

                return answer(url, userToken);
            }
        }

        private string dbPath = null!;
        private Factory factory = null!;
        private BookRepo repo = null!;
        private TokenRepo tokens = null!;
        private readonly Mock<IBookApiService> api = new();
        private readonly Mock<IBookHistoricSyncService> historic = new();

        [TestInitialize]
        public void Init()
        {
            dbPath = Path.Combine(Path.GetTempPath(), $"bookshelf-test-{Guid.NewGuid():N}.db");
            factory = new(new DbContextOptionsBuilder<BookshelfDbContext>()
                .UseSqlite($"Filename={dbPath};Pooling=False")
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);

            using var db = factory.CreateDbContext();
            db.Database.EnsureCreated();
            db.User.Add(new UserDTO { Id = 1, Token = "old", RefreshToken = "refresh" });
            db.SaveChanges();

            repo = new BookRepo(factory);
            tokens = new TokenRepo(new Utils.FakeSecureStore(), factory);
            SetupPull();
        }

        [TestCleanup]
        public void Cleanup() => File.Delete(dbPath);

        private void SetupPull(params Book[] books) =>
            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ReturnsAsync(new ServiceResponse { Success = true, Content = books.ToList() });

        private SyncCycle Cycle() => new(new Mock<IUserService>().Object, new BookSyncService(api.Object, repo, new SyncCursorRepo(factory)), historic.Object);

        private async Task<Book> SeedPendingAsync(string title)
        {
            Book book = new() { Title = title, UserId = 1, BookId = Guid.NewGuid(), SyncStatus = BookSyncStatus.Pending };
            await repo.CreateAsync(book);
            return book;
        }

        [TestMethod]
        public async Task Book_that_cannot_be_stored_does_not_stop_the_others_nor_the_push()
        {
            await SeedPendingAsync("Local");
            DateTime day = new(2026, 1, 1);
            SetupPull(
                new Book { Title = "A", Id = 1, UpdatedAt = day },
                new Book { Title = null!, Id = 2, UpdatedAt = day.AddDays(1) },
                new Book { Title = "C", Id = 3, UpdatedAt = day.AddDays(2) });
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).ReturnsAsync(new ServiceResponse { Success = true, Content = 9 });

            SyncResult result = await Cycle().RunAsync(1);

            Assert.AreEqual(SyncStatus.Failed, result.Status);
            Assert.AreEqual(0, await repo.CountUnsyncedAsync(1));
            Assert.IsNotNull(await repo.GetByIdAsync(3));

            // The cursor stops before the failure, so the book is received again
            DateTime cursor = await new SyncCursorRepo(factory).GetAsync(SyncCursorKeys.Book);
            Assert.IsTrue(cursor >= day && cursor < day.AddDays(1));
        }

        [TestMethod]
        public async Task Invalid_answer_does_not_stop_the_push()
        {
            await SeedPendingAsync("Local");
            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ThrowsAsync(new JsonException());
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).ReturnsAsync(new ServiceResponse { Success = true, Content = 9 });

            Assert.AreEqual(SyncStatus.Failed, (await Cycle().RunAsync(1)).Status);
            Assert.AreEqual(0, await repo.CountUnsyncedAsync(1));
        }

        [TestMethod]
        public async Task Refused_book_is_reported_and_the_next_is_sent()
        {
            await SeedPendingAsync("Refused");
            await SeedPendingAsync("Accepted");
            api.Setup(x => x.CreateAsync(It.Is<Book>(b => b.Title == "Refused"))).ReturnsAsync(new ServiceResponse { Success = false, Content = "invalid" });
            api.Setup(x => x.CreateAsync(It.Is<Book>(b => b.Title == "Accepted"))).ReturnsAsync(new ServiceResponse { Success = true, Content = 9 });

            SyncResult result = await Cycle().RunAsync(1);

            Assert.AreEqual(SyncStatus.Failed, result.Status);
            StringAssert.Contains(result.Error!.Message, "invalid");
            Assert.AreEqual(1, await repo.CountUnsyncedAsync(1));
        }

        [TestMethod]
        public async Task Without_connection_the_push_stops_at_the_first_book()
        {
            await SeedPendingAsync("A");
            await SeedPendingAsync("B");
            api.Setup(x => x.CreateAsync(It.IsAny<Book>())).ThrowsAsync(new HttpRequestException());

            Assert.AreEqual(SyncStatus.ServerOff, (await Cycle().RunAsync(1)).Status);
            api.Verify(x => x.CreateAsync(It.IsAny<Book>()), Times.Once());
            Assert.HasCount(2, await repo.GetPendingPushAsync(1));
        }

        [TestMethod]
        public async Task Canceled_cycle_stores_and_sends_nothing_else()
        {
            await SeedPendingAsync("Local");
            using CancellationTokenSource cancellation = new();
            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ReturnsAsync(() =>
            {
                cancellation.Cancel();
                return new ServiceResponse { Success = true, Content = new List<Book> { new() { Title = "Remote", Id = 1, UpdatedAt = new DateTime(2026, 1, 1) } } };
            });

            Assert.AreEqual(SyncStatus.Sleeping, (await Cycle().RunAsync(1, cancellationToken: cancellation.Token)).Status);

            Assert.IsNull(await repo.GetByIdAsync(1));
            Assert.AreEqual(DateTime.MinValue, await new SyncCursorRepo(factory).GetAsync(SyncCursorKeys.Book));
            api.Verify(x => x.CreateAsync(It.IsAny<Book>()), Times.Never());
        }

        [TestMethod]
        public async Task Expired_session_and_timeout_have_different_results()
        {
            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ReturnsAsync(new ServiceResponse { Success = false, TryRefreshToken = true });
            Assert.AreEqual(SyncStatus.Unauthorized, (await Cycle().RunAsync(1)).Status);

            api.Setup(x => x.GetByLastUpdateAsync(It.IsAny<DateTime>(), 1)).ThrowsAsync(new TaskCanceledException());
            Assert.AreEqual(SyncStatus.ServerOff, (await Cycle().RunAsync(1)).Status);
        }

        private static ApiResp Unauthorized => new() { Success = false, TryRefreshToken = true, StatusCode = 401, Content = "" };

        [TestMethod]
        public async Task Simultaneous_requests_refresh_the_token_only_once()
        {
            FakeHttp http = new(tokens, (url, token) =>
                url.EndsWith("/refresh") ? new ApiResp { Success = true, StatusCode = 200, Content = "{\"token\":\"new\"}" }
                : token == "new" ? new ApiResp { Success = true, StatusCode = 200, Content = "ok" }
                : Unauthorized);

            ApiResp[] answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => http.AuthRequestAsync(RequestsTypes.Get, "/books")));

            Assert.IsTrue(answers.All(x => x.Success));
            Assert.AreEqual(1, http.Refreshes);

            // The answer had no refresh token: the current one is kept
            Assert.AreEqual(new AuthTokens(1, "new", "refresh"), await tokens.GetAsync());
        }

        [TestMethod]
        public async Task Lost_tokens_ask_to_sign_in_again()
        {
            await tokens.SaveAsync(new AuthTokens(1, null, null));
            FakeHttp http = new(tokens, (_, _) => throw new InvalidOperationException("Nothing should be sent."));

            Assert.IsTrue((await http.AuthRequestAsync(RequestsTypes.Get, "/books")).TryRefreshToken);
        }

        [TestMethod]
        public async Task Only_a_refused_refresh_ends_the_session()
        {
            FakeHttp refused = new(tokens, (_, _) => Unauthorized);
            Assert.IsTrue((await refused.AuthRequestAsync(RequestsTypes.Get, "/books")).TryRefreshToken);

            FakeHttp unstable = new(tokens, (url, _) => url.EndsWith("/refresh") ? new ApiResp { Success = false, StatusCode = 500, Content = "" } : Unauthorized);
            await Assert.ThrowsExactlyAsync<HttpRequestException>(() => unstable.AuthRequestAsync(RequestsTypes.Get, "/books"));
        }
    }
}
