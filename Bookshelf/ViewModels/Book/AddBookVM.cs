using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.Input;
using Models;
using Models.Books.GoogleApi;
using Models.DTOs;
using Services.Books.Interfaces;
using Services.Utils;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Bookshelf.ViewModels.Book
{
    public partial class AddBookVM(IBookService bookBLL) : ViewModelBase, IQueryAttributable
    {
        private int? rate;

        public int? Rate
        {
            get => rate; set
            {
                SetProperty(ref (rate), value);
            }
        }

        private UIGoogleBook UIGoogleBook { get; set; }

        #region Properties


        private string LocalId, BookId, GoogleKey;

        private string title, subTitle, volume, authors, year, isbn, pages, genre, comment, situation, cover;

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
                if (value != title)
                {
                    SetProperty(ref (title), value);
                }
            }
        }

        public string SubTitle
        {
            get => subTitle; set
            {
                if (value != subTitle)
                {
                    SetProperty(ref (subTitle), value);
                }
            }
        }

        public string Volume
        {
            get => volume; set
            {
                if (value != volume)
                {
                    SetProperty(ref (volume), value);
                }
            }
        }

        public string Authors
        {
            get => authors; set
            {
                if (value != authors)
                {
                    SetProperty(ref (authors), value);
                }
            }
        }

        public string Year
        {
            get => year; set
            {
                if (value != year)
                {
                    SetProperty(ref (year), value);
                }
            }
        }

        public string Isbn
        {
            get => isbn; set
            {
                if (value != isbn)
                {
                    SetProperty(ref (isbn), value);
                }
            }
        }

        public string Pages
        {
            get => pages; set
            {
                if (value != pages)
                {
                    SetProperty(ref (pages), value);
                }
            }
        }

        public string Genre
        {
            get => genre; set
            {
                if (value != genre)
                {
                    SetProperty(ref (genre), value);
                }
            }
        }

        public string Comment
        {
            get => comment; set
            {
                if (value != comment)
                {
                    SetProperty(ref (comment), value);
                }
            }
        }

        public string Situation
        {
            get => situation; set
            {
                if (value != situation)
                {
                    SetProperty(ref (situation), value);
                }
            }
        }

        #endregion

        #region Ui properties

        private ObservableCollection<string> statusList = ["Nenhuma", "Vou ler", "Lendo", "Lido", "Interrompido"];

        public ObservableCollection<string> StatusList
        {
            get => statusList; set
            {
                if (value != statusList)
                {
                    SetProperty(ref (statusList), value);
                }
            }
        }

        private bool ratingBarIsVisible, lblRatingBarIsVisible, edtCommentIsVisible, imgCoverIsVisible = false;

        public bool RatingBarIsVisible
        {
            get => ratingBarIsVisible; set
            {
                if (value != ratingBarIsVisible)
                {
                    SetProperty(ref (ratingBarIsVisible), value);
                }
            }
        }

        public bool LblRatingBarIsVisible
        {
            get => lblRatingBarIsVisible; set
            {
                if (value != lblRatingBarIsVisible)
                {
                    SetProperty(ref (lblRatingBarIsVisible), value);
                }
            }
        }

        public bool EdtCommentIsVisible
        {
            get => edtCommentIsVisible; set
            {
                if (value != edtCommentIsVisible)
                {
                    SetProperty(ref (edtCommentIsVisible), value);
                }
            }
        }

        public bool ImgCoverIsVisible
        {
            get => imgCoverIsVisible; set
            {
                if (value != imgCoverIsVisible)
                {
                    SetProperty(ref (imgCoverIsVisible), value);
                }
            }
        }

        private int pkrStatusSelectedIndex = 1;

        public int PkrStatusSelectedIndex
        {
            get => pkrStatusSelectedIndex;
            set
            {
                if (value != pkrStatusSelectedIndex)
                {
                    SetProperty(ref (pkrStatusSelectedIndex), value);

                    //fields visibilities conditions acoording selected situation reading
                    RatingBarIsVisible = LblRatingBarIsVisible = EdtCommentIsVisible = pkrStatusSelectedIndex == 3;
                }
            }
        }

        #region btnInsert propeties

        private bool btnInsertIsVisible = true, btnInsertIsEnabled = true, lblTitleIsEnabled = true;
        private string btnInsertText, btnAddBookImageSourceGlyph;

        public bool BtnInsertIsVisible
        {
            get => btnInsertIsVisible; set
            {
                if (value != btnInsertIsVisible)
                {
                    SetProperty(ref (btnInsertIsVisible), value);
                }
            }
        }

        public bool BtnInsertIsEnabled
        {
            get => btnInsertIsEnabled; set
            {
                if (value != btnInsertIsEnabled)
                {
                    SetProperty(ref (btnInsertIsEnabled), value);
                }
            }
        }

        public bool LblTitleIsEnabled
        {
            get => lblTitleIsEnabled; set
            {
                if (value != lblTitleIsEnabled)
                {
                    SetProperty(ref (lblTitleIsEnabled), value);
                }
            }
        }

        public string BtnInsertText
        {
            get => btnInsertText; set
            {
                if (value != btnInsertText)
                {
                    SetProperty(ref (btnInsertText), value);
                }
            }
        }

        public string BtnAddBookImageSourceGlyph
        {
            get => btnAddBookImageSourceGlyph; set
            {
                if (value != btnAddBookImageSourceGlyph)
                {
                    SetProperty(ref (btnAddBookImageSourceGlyph), value);
                }
            }
        }

        [RelayCommand]
        public async Task InsertBook()
        {
            if (!await VerrifyFields())
                return;

            BtnInsertIsEnabled = false;

            try
            {
                Models.DTOs.Book book = BuildBookFromFields();
                bool isUpdate = !string.IsNullOrEmpty(LocalId);
                int uid = ((App)Application.Current).Uid.Value;

                Models.Responses.ServiceResponse response = isUpdate
                    ? await bookBLL.UpdateAsync(uid, IsOn, book)
                    : await bookBLL.AddAsync(uid, IsOn, book);

                //stays on the page, so what was typed is not lost
                if (!response.Success)
                {
                    await ShowAlertAsync(response.Content as string
                        ?? (isUpdate ? "Ocorreu um erro ao atualizar o livro" : "Ocorreu um erro ao cadastrar o livro"));
                    return;
                }
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(AddBookVM), ex.ToString());
                await ShowAlertAsync("Ocorreu um erro ao salvar o livro");
                return;
            }
            finally
            {
                BtnInsertIsEnabled = true;
            }

            await ShowSavedMessageAsync();

            await Shell.Current.GoToAsync("..");
        }

        private Models.DTOs.Book BuildBookFromFields()
        {
            Models.DTOs.Book book = new()
            {
                Title = Title.Trim().Truncate(100),
                SubTitle = SubTitle.Truncate(100),
                Authors = Authors.Truncate(150),
                Year = ParseNumber(Year),
                Isbn = Isbn.Truncate(100),
                Pages = ParseNumber(Pages),
                Genre = Genre.Truncate(50),
                Volume = ParseNumber(Volume),
                Cover = Cover?.Length > 2000 ? null : Cover,
                GoogleId = GoogleKey,
                Status = Status.None,
                Score = 0,
                Comment = "",
            };

            if (PkrStatusSelectedIndex > 0)
            {
                book.Status = (Status)PkrStatusSelectedIndex;
                book.Score = book.Status == Status.Read ? Rate ?? 0 : 0;
                book.Comment = Comment.Truncate(350);
            }

            if (!string.IsNullOrEmpty(LocalId))
            {
                book.LocalId = Convert.ToInt32(LocalId);

                if (!string.IsNullOrEmpty(BookId))
                    book.Id = Convert.ToInt32(BookId);
            }

            return book;
        }

        private async Task ShowSavedMessageAsync()
        {
            bool isUpdate = !string.IsNullOrEmpty(LocalId);

            string message = PkrStatusSelectedIndex == (int)Status.Read
                ? (isUpdate ? "Livro e avaliação atualizados" : "Livro e avaliação cadastrados")
                : (isUpdate ? "Livro atualizado" : "Livro cadastrado");

            if (DeviceInfo.Platform == DevicePlatform.iOS || DeviceInfo.Platform == DevicePlatform.Android)
                await Toast.Make(message, ToastDuration.Short, 15).Show();
            else
                await ShowAlertAsync(message, "");
        }

        private static Task ShowAlertAsync(string message, string title = "Aviso")
            => Application.Current.Windows[0].Page.DisplayAlertAsync(title, message, null, "Ok");

        /// <summary>
        /// Only digits are accepted: null when empty or invalid.
        /// </summary>
        private static int? ParseNumber(string text)
            => int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : null;

        #endregion
        #endregion

        public async void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            if (query != null)
            {
                if (query.TryGetValue("Id", out var idValue))
                    LocalId = idValue.ToString();

                if (query.TryGetValue("GoogleBook", out var googleBookValue))
                    UIGoogleBook = googleBookValue as UIGoogleBook;
            }

            Rate = 0;
            Situation = "0";
            BtnInsertText = "Cadastrar";
            BtnAddBookImageSourceGlyph = IconFont.Plus;
            pkrStatusSelectedIndex = 1;

            //saving before the book is loaded would overwrite it with an incomplete form
            BtnInsertIsEnabled = false;

            try
            {
                await LoadAsync();
                BtnInsertIsEnabled = true;
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(AddBookVM), ex.ToString());
                await ShowAlertAsync("Não foi possível carregar o livro");
            }
        }

        private async Task LoadAsync()
        {
            int uid = ((App)Application.Current).Uid.Value;

            if (!string.IsNullOrEmpty(LocalId))
            {
                BuildBook(await bookBLL.GetAsync(uid, Convert.ToInt32(LocalId))
                    ?? throw new InvalidOperationException($"Book {LocalId} not found."));
                return;
            }

            if (UIGoogleBook is not null)
            {
                GetGoogleBookAsync(UIGoogleBook);

                Models.DTOs.Book _book = await bookBLL.GetbyTitleOrGoogleIdAsync(uid, Title.Truncate(100), UIGoogleBook.Id);

                if (_book is not null)
                {
                    LocalId = _book.LocalId.ToString();
                    BuildBook(_book);
                    return;
                }
            }
            else
                Cover = Title = SubTitle = Authors = Year = Pages = "";

            RatingBarIsVisible = LblRatingBarIsVisible = EdtCommentIsVisible = false;
            Isbn = Genre = Volume = "";
        }

        protected void GetGoogleBookAsync(UIGoogleBook uIGoogleBook)
        {
            GoogleKey = uIGoogleBook.Id;
            Cover = uIGoogleBook.Thumbnail;
            Title = uIGoogleBook.Title;
            SubTitle = uIGoogleBook.Subtitle;
            Authors = uIGoogleBook.Authors;
            Year = uIGoogleBook.PublishedDate;
            Pages = uIGoogleBook.PageCount > 0 ? uIGoogleBook.PageCount.ToString() : "";

            if (!string.IsNullOrEmpty(Cover))
            {
                ImgCoverIsVisible = true;
                LblTitleIsEnabled = false;
            }
        }

        protected void BuildBook(Models.DTOs.Book book)
        {
            BookId = book.Id.ToString();
            Title = book.Title;
            SubTitle = book.SubTitle;
            Authors = book.Authors;
            Year = book.Year.ToString();
            Isbn = book.Isbn;
            Pages = book.Pages.ToString();
            Genre = book.Genre;
            Volume = book.Volume.ToString();
            Comment = book.Comment;
            PkrStatusSelectedIndex = Convert.ToInt32(book.Status);

            //the stored values win: the search result only fills what is missing
            if (!string.IsNullOrEmpty(book.GoogleId))
                GoogleKey = book.GoogleId;

            if (!string.IsNullOrEmpty(book.Cover))
                Cover = book.Cover.ToSecureUrl();

            if (!string.IsNullOrEmpty(Cover))
            {
                ImgCoverIsVisible = true;
                LblTitleIsEnabled = false;
            }

            if (book.Status > 0)
            {
                Situation = book.Status.ToString();
                Rate = book.Score ?? 0;

                Comment = book.Comment;
            }
            else
            {
                RatingBarIsVisible = LblRatingBarIsVisible = EdtCommentIsVisible = false;
                Situation = "0";
                Rate = null;
                Comment = "";
            }

            BtnAddBookImageSourceGlyph = IconFont.Edit;
            BtnInsertText = "Alterar";
            BtnInsertIsVisible = true;
        }

        private async Task<bool> VerrifyFields()
        {
            string message = null;

            if (string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Authors) || string.IsNullOrEmpty(Pages))
                message = "Preencha os campos obrigatórios";
            else if (ParseNumber(Pages) is null or 0)
                message = "Informe um número de páginas válido";
            else if (!string.IsNullOrEmpty(Year) && ParseNumber(Year) is null)
                message = "Informe um ano válido";
            else if (!string.IsNullOrEmpty(Volume) && ParseNumber(Volume) is null)
                message = "Informe um volume válido";

            if (message is not null)
                await ShowAlertAsync(message);

            return message is null;
        }
    }
}