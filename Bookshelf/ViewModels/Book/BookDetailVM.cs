using Services.Utils;
using Bookshelf.Views;
using CommunityToolkit.Mvvm.Input;
using Models.DTOs;
using Services.Books.Interfaces;
using System.Collections.ObjectModel;

namespace Bookshelf.ViewModels.Book
{
    public partial class BookDetailVM(IBookService _booksServices) : ViewModelBase, IQueryAttributable
    {

        #region bind variables.

        private string title, authors, pages, genre, situation, comment, subtitleAndVol, cover;
        private int? rate;

        public int? Rate
        {
            get => rate; set
            {
                SetProperty(ref (rate), value);
            }
        }

        public string Cover
        {
            get => cover; set
            {
                if (value != cover)
                {
                    SetProperty(ref (cover), value);
                }
            }
        }

        public string Title
        {
            get => title; set
            {
                if (title != value)
                {
                    SetProperty(ref (title), value);
                }
            }
        }

        public string Authors
        {
            get => authors; set
            {
                if (authors != value)
                {
                    SetProperty(ref (authors), value);
                }
            }
        }

        public string Pages
        {
            get => pages; set
            {
                if (pages != value)
                {
                    SetProperty(ref (pages), value);
                }
            }
        }

        public string Genre
        {
            get => genre; set
            {
                if (genre != value)
                {
                    SetProperty(ref (genre), value);
                }
            }
        }

        public string Situation
        {
            get => situation; set
            {
                if (situation != value)
                {
                    SetProperty(ref (situation), value);
                }
            }
        }

        public string SubtitleAndVol
        {
            get => subtitleAndVol; set
            {
                if (subtitleAndVol != value)
                {
                    SetProperty(ref (subtitleAndVol), value);
                }
            }
        }
        public string Comment
        {
            get => comment; set
            {
                if (comment != value)
                {
                    SetProperty(ref (comment), value);
                }
            }
        }

        #endregion

        private int LocalId { get; set; }

        private Status StatusOri { get; set; }

        private int RateOri { get; set; }

        private string CommentOri { get; set; }

        /// <summary>
        /// false until the book is loaded: saving before that would overwrite it
        /// </summary>
        private bool IsLoaded { get; set; }

        #region Ui properties

        private ObservableCollection<string> statusList = ["Nenhuma", "Vou ler", "Lendo", "Lido", "Interrompido"];

        public ObservableCollection<string> StatusList
        {
            get => statusList; set
            {
                if (statusList != value)
                {
                    SetProperty(ref (statusList), value);
                }
            }
        }

        private bool ratingBarIsVisible, lblRatingBarIsVisible, edtCommentIsVisible, lblHSituationIsVisible, imgCoverIsVisible = false;

        public bool RatingBarIsVisible
        {
            get => ratingBarIsVisible; set
            {
                if (ratingBarIsVisible != value)
                {
                    SetProperty(ref (ratingBarIsVisible), value);
                }
            }
        }

        public bool LblRatingBarIsVisible
        {
            get => lblRatingBarIsVisible; set
            {
                if (lblRatingBarIsVisible != value)
                {
                    SetProperty(ref (lblRatingBarIsVisible), value);
                }
            }
        }

        public bool EdtCommentIsVisible
        {
            get => edtCommentIsVisible; set
            {
                if (edtCommentIsVisible != value)
                {
                    SetProperty(ref (edtCommentIsVisible), value);
                }
            }
        }

        public bool LblHSituationIsVisible
        {
            get => lblHSituationIsVisible; set
            {
                if (lblHSituationIsVisible != value)
                {
                    SetProperty(ref (lblHSituationIsVisible), value);
                }
            }
        }

        private string btnConfText = "Confirmar";

        public string BtnConfText
        {
            get => btnConfText; set
            {
                if (btnConfText != value)
                {
                    SetProperty(ref (btnConfText), value);
                }
            }
        }

        private int pkrStatusSelectedIndex = 0;

        public int PkrStatusSelectedIndex
        {
            get => pkrStatusSelectedIndex;
            set
            {
                if (pkrStatusSelectedIndex != value)
                {
                    SetProperty(ref (pkrStatusSelectedIndex), value);

                    switch ((Status)pkrStatusSelectedIndex)
                    {
                        case Status.None:
                            RatingBarIsVisible = LblRatingBarIsVisible = EdtCommentIsVisible = false;
                            break;
                        case Status.Reading:
                        case Status.Interrupted:
                        case Status.IllRead:
                            RatingBarIsVisible = LblRatingBarIsVisible = EdtCommentIsVisible = false;
                            break;
                        case Status.Read:
                            EdtCommentIsVisible = RatingBarIsVisible = LblRatingBarIsVisible = true;
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        public bool ImgCoverIsVisible
        {
            get => imgCoverIsVisible; set
            {
                if (value != imgCoverIsVisible)
                {
                    SetProperty(ref imgCoverIsVisible, value);
                }
            }
        }

        #endregion

        [RelayCommand]
        public async Task Confirm() => await UpdateBookSituation();

        [RelayCommand]
        public async Task CallHistoric()
        {
            try
            {
                //read again: the sync may have sent the book after the page was opened
                Models.DTOs.Book book = await _booksServices.GetAsync(((App)Application.Current).Uid.Value, LocalId);

                if (book?.Id > 0)
                    await Shell.Current.GoToAsync($"{nameof(Models.DTOs.BookHistoric)}?BookId={book.Id}");
                else
                    await ShowAlertAsync("O histórico estará disponível depois que o livro for sincronizado.");
            }
            catch (Exception ex)
            {
                await HandleErrorAsync(ex, "Não foi possível abrir o histórico");
            }
        }

        [RelayCommand]
        public async Task NavToUpdateBook() => await Shell.Current.GoToAsync($"{nameof(AddBook)}?Id={LocalId}", true);

        [RelayCommand]
        public async Task InactivateBook()
        {
            if (!IsLoaded || !await Application.Current.Windows[0].Page.DisplayAlertAsync("Confirmação", $"Deseja excluir o livro \"{Title}\"?", "Sim", "Cancelar"))
                return;

            try
            {
                await _booksServices.InactivateBookAsync(((App)Application.Current).Uid.Value, IsOn, LocalId);
            }
            catch (Exception ex)
            {
                await HandleErrorAsync(ex, "Ocorreu um erro ao excluir o livro");
                return;
            }

            await ShowAlertAsync("Livro excluído!");
            await Shell.Current.GoToAsync("..");
        }

        public void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            LocalId = Convert.ToInt32(query["Id"]);

            _ = LoadAsync();
        }

        private async Task LoadAsync()
        {
            IsLoaded = false;

            try
            {
                await GetBook(LocalId);
                IsLoaded = true;
            }
            catch (Exception ex)
            {
                await HandleErrorAsync(ex, "Não foi possível carregar o livro");
            }
        }

        private async Task GetBook(int bookId)
        {
            Models.DTOs.Book book = await _booksServices.GetAsync(((App)Application.Current).Uid.Value, bookId)
                ?? throw new InvalidOperationException($"Book {bookId} not found.");

            string subtitleAndVol = "";

            if (!string.IsNullOrEmpty(book.SubTitle))
                subtitleAndVol = book.SubTitle;

            if (!string.IsNullOrEmpty(book.SubTitle) && book.Volume != null)
                subtitleAndVol += "; ";

            if (book.Volume != null)
                subtitleAndVol += "Vol.: " + book.Volume;

            Cover = book.Cover.ToSecureUrl();
            ImgCoverIsVisible = !string.IsNullOrEmpty(book.Cover);

            Title = book.Title;
            Authors = book.Authors;
            Genre = book.Genre;
            Pages = book.Pages.ToString();
            SubtitleAndVol = subtitleAndVol;

            LblHSituationIsVisible = true;

            StatusOri = book.Status ?? Status.None;

            if (StatusOri != Status.None)
            {
                Situation = StatusOri.ToString();
                Rate = RateOri = book.Score ?? 0;
                Comment = CommentOri = book.Comment ?? "";
                BtnConfText = "Salvar";
            }
            else
            {
                Situation = "0";
                Rate = RateOri = 0;
                Comment = CommentOri = "";
            }

            //also shows or hides the rating and the comment
            PkrStatusSelectedIndex = (int)StatusOri;
        }

        /// <summary>
        /// update book situation
        /// </summary>
        private async Task UpdateBookSituation()
        {
            if (!IsLoaded)
                return;

            Status status = (Status)PkrStatusSelectedIndex;

            //rating and comment are only shown, and so only changed, for read books
            bool changed = status != StatusOri
                || (status == Status.Read && ((Rate ?? 0) != RateOri || (Comment ?? "") != CommentOri));

            if (!changed)
            {
                await ShowAlertAsync("Sem alterações");
                return;
            }

            try
            {
                //same rules of the edit page
                int score = status == Status.Read ? Rate ?? 0 : 0;
                string newComment = status == Status.None ? "" : Comment ?? "";

                await _booksServices.UpdateBookSituationAsync(((App)Application.Current).Uid.Value, IsOn, LocalId, status, score, newComment);
            }
            catch (Exception ex)
            {
                await HandleErrorAsync(ex, "Ocorreu um erro ao alterar a situação");
                return;
            }

            await ShowAlertAsync("Situação alterada");
            await Shell.Current.GoToAsync("..");
        }

        private static Task ShowAlertAsync(string message)
            => Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", message, null, "Ok");

        private static Task HandleErrorAsync(Exception ex, string message)
        {
            App.WriteCrashLog(nameof(BookDetailVM), ex.ToString());
            return ShowAlertAsync(message);
        }
    }
}
