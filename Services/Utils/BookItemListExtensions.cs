using Models.Books;
using Models.Books.Historic;
using System.Collections.ObjectModel;

namespace Services.Utils
{
    /// <summary>
    /// Makes a list equal to newItems touching only what changed, so the screen keeps its scroll position.
    /// </summary>
    public static class BookItemListExtensions
    {
        public static void UpdateTo(this ObservableCollection<UIBookItem> list, IReadOnlyList<UIBookItem> newItems) =>
            UpdateTo(list, newItems, x => x.Id, HasSameContent);

        public static void UpdateTo(this ObservableCollection<UIBookHistoric> list, IReadOnlyList<UIBookHistoric> newItems) =>
            UpdateTo(list, newItems, x => x.Id, (a, b) => a == b);

        private static void UpdateTo<T>(ObservableCollection<T> list, IReadOnlyList<T> newItems, Func<T, int> getId, Func<T, T, bool> hasSameContent)
        {
            for (int i = 0; i < newItems.Count; i++)
            {
                T newItem = newItems[i];
                int current = i;

                while (current < list.Count && getId(list[current]) != getId(newItem))
                    current++;

                if (current == list.Count)
                {
                    list.Insert(i, newItem);
                    continue;
                }

                if (current != i)
                    list.Move(current, i);

                if (!hasSameContent(list[i], newItem))
                    list[i] = newItem;
            }

            while (list.Count > newItems.Count)
                list.RemoveAt(list.Count - 1);
        }

        private static bool HasSameContent(UIBookItem a, UIBookItem b) =>
            a.Title == b.Title && a.SubtitleAndVol == b.SubtitleAndVol && a.Authors == b.Authors
            && a.Pages == b.Pages && a.Rate == b.Rate && a.Cover == b.Cover;
    }
}
