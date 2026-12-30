using Models;
using Models.Books.Historic;
using Models.DTOs;
using Repos.Interfaces;
using Services.Books.Historic.Interfaces;
using System.Net;

namespace Services.Books.Historic
{
    public class BookHistoricService(IBookHistoricRepo bookHistoricRepo) : IBookHistoricService
    {
        private const int AddedTypeId = 1;

        private const int StatusFieldId = 8;

        public async Task<List<int>> GetListIdsAsync(int uid, int? bookId = null) => await bookHistoricRepo.GetLocalIdsAsync(uid, bookId);

        public async Task<List<UIBookHistoric>> GetListItemsAsync(int uid, IReadOnlyCollection<int> localIds, bool showBookTitle)
        {
            List<BookHistoric> list = await bookHistoricRepo.GetByLocalIdsAsync(uid, localIds);

            return list.ConvertAll(x => new UIBookHistoric
            {
                Id = x.LocalId!.Value,
                HistoricDate = BuildDate(x.CreatedAt),
                BookHistoricIcon = x.TypeId == AddedTypeId ? IconFont.Plus : IconFont.Pen,
                BookHistoricText = BuildText(x, showBookTitle),
                BookTitle = x.BookTitle,
            });
        }

        /// <summary>
        /// The dates come from the server in UTC, as all the dates used by the synchronization.
        /// </summary>
        private static string BuildDate(DateTime? createdAt) => createdAt is null
            ? ""
            : string.Format("Em {0:dd/MM/yyyy} às {0:H:mm}", DateTime.SpecifyKind(createdAt.Value, DateTimeKind.Utc).ToLocalTime());

        /// <summary>
        /// HTML text. What was typed by the user is encoded, so it is shown as it was typed.
        /// </summary>
        private static string BuildText(BookHistoric historic, bool showBookTitle)
        {
            List<string> lines = [];

            if (showBookTitle)
            {
                // A book deleted before the first sync of this device is never stored here
                string title = string.IsNullOrEmpty(historic.BookTitle) ? "Livro excluído" : historic.BookTitle;
                lines.Add($"<strong>{WebUtility.HtmlEncode(title)}</strong><br>");
            }

            if (historic.TypeId == AddedTypeId)
                lines.Add(showBookTitle ? "Livro Adicionado!" : "<strong>Livro Adicionado!</strong>");
            else
                foreach (BookHistoricItem item in historic.BookHistoricItems ?? [])
                {
                    string from = string.IsNullOrEmpty(item.UpdatedFrom) ? "" : $"de {BuildValue(item, item.UpdatedFrom)} ";

                    lines.Add($"<strong>{WebUtility.HtmlEncode(item.BookFieldName)}</strong>: {from}para {BuildValue(item, item.UpdatedTo)};");
                }

            return string.Join("<br>", lines);
        }

        private static string BuildValue(BookHistoricItem item, string? value)
        {
            if (string.IsNullOrEmpty(value))
                return "vazio";

            if (item.BookFieldId == StatusFieldId && int.TryParse(value, out int statusId))
                value = BookHistoricItem.BuildStatusText(statusId);

            return $"'{WebUtility.HtmlEncode(value)}'";
        }
    }
}
