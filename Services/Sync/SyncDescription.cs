using Models;
using Models.Exceptions;

namespace Services.Sync
{
    /// <summary>
    /// What the user reads about the synchronization.
    /// </summary>
    public static class SyncDescription
    {
        private const int MaxBooks = 5;

        public static string GetShort(SyncStatus status, bool isOnline, int unsynced) => status switch
        {
            _ when !isOnline => "Sem conexão",
            SyncStatus.Processing => "Sincronizando...",
            SyncStatus.ServerOff => "Servidor indisponível",
            SyncStatus.Failed => "Sincronização incompleta",
            SyncStatus.Unauthorized => "Sessão expirada",
            _ when unsynced > 0 => "Alterações a enviar",
            _ => "Sincronizado"
        };

        /// <param name="unsynced">how many books have changes not sent</param>
        /// <param name="lastSync">local time, or the minimum value when it never happened</param>
        public static string GetDetails(SyncStatus status, bool isOnline, int unsynced, DateTime lastSync, Exception? error)
        {
            List<string> lines = [];

            if (!isOnline)
                lines.Add("As alterações ficam salvas neste aparelho e serão enviadas quando a conexão voltar.");
            else if (status == SyncStatus.ServerOff)
                lines.Add("O servidor não respondeu. O aplicativo tenta de novo automaticamente.");

            lines.Add(lastSync == DateTime.MinValue
                ? "Ainda não houve uma sincronização."
                : $"Última sincronização: {lastSync:dd/MM/yyyy HH:mm}");

            if (unsynced > 0)
                lines.Add($"Livros com alterações não enviadas: {unsynced}");

            if (status == SyncStatus.Failed)
            {
                List<BookNotSyncedException> books = (error is AggregateException all ? all.InnerExceptions : [])
                    .OfType<BookNotSyncedException>().ToList();

                lines.AddRange(books.Take(MaxBooks).Select(x => $"• {x.Title ?? "Livro sem título"}: {(x.IsSending ? "não enviado" : "não recebido")}"));

                if (books.Count > MaxBooks)
                    lines.Add($"E mais {books.Count - MaxBooks}.");

                if (books.Count == 0)
                    lines.Add("Ocorreu um erro. O aplicativo tenta de novo automaticamente.");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}
