using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.Books.GoogleApi;
using Services.Books;
using Services.Utils;

namespace ServiceTests.Books
{
    [TestClass]
    public class BookSearchTests
    {
        private static (List<UIGoogleBook>, int) Page(string title, int count, int total)
            => (Enumerable.Range(0, count).Select(_ => new UIGoogleBook { Title = title }).ToList(), total);

        [TestMethod]
        public async Task Late_answer_of_the_previous_search_is_discarded()
        {
            Dictionary<string, TaskCompletionSource<(List<UIGoogleBook>, int)>> answers = new() { ["dom"] = new(), ["duna"] = new() };
            BookSearch search = new((text, _, _) => answers[text].Task);

            search.Reset("dom");
            var old = search.LoadNextAsync();
            search.Reset("duna");
            var current = search.LoadNextAsync();

            // The old one ends first, and must neither be shown nor release the current one
            answers["dom"].SetResult(Page("dom", 10, 50));
            Assert.IsNull(await old);
            Assert.IsNull(await search.LoadNextAsync());

            answers["duna"].SetResult(Page("duna", 2, 2));
            Assert.AreEqual("duna", (await current)![0].Title);
            Assert.IsFalse(search.HasMore);
        }

        [TestMethod]
        public async Task Canceled_request_is_not_an_error()
        {
            BookSearch search = new(async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return Page("", 0, 0); });

            search.Reset("dom");
            var old = search.LoadNextAsync();
            search.Reset(null);

            Assert.IsNull(await old);
            Assert.IsFalse(search.HasMore);
        }

        [TestMethod]
        public async Task Page_that_failed_is_loaded_again()
        {
            List<int> asked = [];
            bool fail = false;
            BookSearch search = new((text, page, _) =>
            {
                asked.Add(page);
                return fail ? throw new TaskCanceledException("timeout") : Task.FromResult(Page(text, page == 3 ? 5 : 10, 25));
            });

            search.Reset("dom");
            await search.LoadNextAsync();

            fail = true;
            await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => search.LoadNextAsync());

            fail = false;
            Assert.HasCount(10, (await search.LoadNextAsync())!);
            Assert.HasCount(5, (await search.LoadNextAsync())!);
            Assert.IsNull(await search.LoadNextAsync());
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 3 }, asked);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("  ")]
        public async Task Empty_text_asks_nothing(string? text)
        {
            BookSearch search = new((_, _, _) => throw new InvalidOperationException());
            search.Reset(text);
            Assert.IsNull(await search.LoadNextAsync());
        }

        [TestMethod]
        [DataRow("To Be OR NOT to Be", "to be or not to be")]
        [DataRow(" Memórias ", "memorias")]
        [DataRow("It", "title:it")]
        public void Query_has_no_operators_and_is_never_too_short(string typed, string expected)
            => Assert.AreEqual(expected, OpenLibraryApiService.BuildQuery(typed));

        [TestMethod]
        public void Subtitle_comes_from_the_same_source_as_the_title()
        {
            (List<UIGoogleBook> books, int total) = OpenLibraryApiService.BuildListBooksResult("""
                {"num_found":2,"docs":[
                {"key":"/works/OL1W","title":"Dune","subtitle":"A Novel","editions":{"docs":[{"title":"Duna"}]}},
                {"key":"/works/OL2W","title":"Emma","subtitle":"A Tale","author_name":["A","B"],"number_of_pages_median":9}]}
                """);

            Assert.AreEqual(2, total);
            Assert.AreEqual("Duna", books[0].Title);
            Assert.AreEqual("", books[0].Subtitle);
            Assert.IsFalse(books[0].HasPageCount);
            Assert.AreEqual("A Tale", books[1].Subtitle);
            Assert.AreEqual("A; B", books[1].Authors);
        }

        [TestMethod]
        [DataRow("http://books.google.com/x?a=http://b", "https://books.google.com/x?a=http://b")]
        [DataRow("https://covers.openlibrary.org/b/id/1-M.jpg", "https://covers.openlibrary.org/b/id/1-M.jpg")]
        [DataRow("cover.jpg", "cover.jpg")]
        [DataRow(null, null)]
        public void Old_covers_are_loaded_with_https(string? stored, string? expected)
            => Assert.AreEqual(expected, stored.ToSecureUrl());
    }
}
