using Bookshelf.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Services.Books.Interfaces;
using Services.User;
using System.Windows.Input;

namespace Bookshelf.ViewModels
{
    public partial class SignInVM(IUserService userBLL, IBookService bookService) : ViewModelBase, IQueryAttributable
    {
        private string email, password, signInText = "Acessar";

        private string version = ((App)Application.Current).Version;

        public string Version
        {
            get => version; set
            {
                if (version != value)
                {
                    SetProperty(ref (version), value);
                }
            }
        }

        public string Email
        {
            get => email;
            set
            {
                if (email != value)
                {
                    SetProperty(ref (email), value);
                }
            }
        }

        public string Password { get => password; set { if (password != value) { SetProperty(ref (password), value); } } }

        public string SignInText { get => signInText; set { if (signInText != value) { SetProperty(ref (signInText), value); } } }

        /// <summary>
        /// fills the email of the account just created
        /// </summary>
        public void ApplyQueryAttributes(IDictionary<string, object> query)
        {
            if (query.TryGetValue(nameof(Email), out object newEmail))
                Email = newEmail as string;
        }

        [RelayCommand]
        private async Task SignIn()
        {
            IsBusy = true;
            try
            {
                if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrEmpty(Password))
                {
                    await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", "Insira seu email e senha.", null, "Ok");
                    return;
                }

                if (!(Connectivity.NetworkAccess == NetworkAccess.Internet))
                {
                    await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", "É necessário ter acesso a internet para efetuar o primeiro acesso.", null, "Ok");
                    return;
                }

                if (Password.Length <= 3)
                {
                    await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", "Digite sua senha", null, "Ok");
                    return;
                }

                SignInText = "Acessando...";

                Models.Responses.ServiceResponse resp = await userBLL.SignIn(Email, Password, ConfirmAccountSwitchAsync);


                if (resp.Success)
                {
                    if (resp.Content is not null and int)
                        ((App)App.Current).Uid = (int)resp.Content;

                    //this page is kept, and would show the password again after signing out
                    Password = "";

                    await Shell.Current.GoToAsync($"{nameof(FirstSyncProcess)}", false);
                }
                else if (resp.ErrorCode != Models.Responses.ErrorCodeTypes.Canceled)
                {
                    string errorMessage = "";

                    if (resp.ErrorCode == Models.Responses.ErrorCodeTypes.InvalidUserPasswordLogin)
                        errorMessage = "Email/senha incorretos";
                    else if (resp.ErrorCode == Models.Responses.ErrorCodeTypes.ServerUnavaliable)
                        errorMessage = "Servidor indisponível. Tente novamente mais tarde.";
                    else errorMessage = "Erro não mapeado, favor entrar em contato com o desenvolvedor.";

                    await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", errorMessage, null, "Ok");
                }
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(SignInVM), ex.ToString());

                string message = ex is HttpRequestException or TaskCanceledException
                    ? "Não foi possível acessar o servidor. Tente novamente mais tarde."
                    : "Ocorreu um erro ao acessar.";

                await Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", message, null, "Ok");
            }
            finally
            {
                SignInText = "Acessar";
                IsBusy = false;
            }
        }

        /// <summary>
        /// signing in with another account deletes what the previous one has not sent
        /// </summary>
        private async Task<bool> ConfirmAccountSwitchAsync(int previousUid)
        {
            int unsynced = await bookService.CountUnsyncedAsync(previousUid);

            return unsynced == 0 || await Application.Current.Windows[0].Page.DisplayAlertAsync("Atenção",
                $"A conta anterior tem {unsynced} livro(s) com alterações não enviadas ao servidor, que serão perdidas. Entrar mesmo assim?", "Entrar", "Cancelar");
        }

        [RelayCommand]
        private async Task CreateUser()
        {
            if (!IsBusy)
                await Shell.Current.GoToAsync($"{nameof(SignUp)}");
        }

        [RelayCommand]
        private async Task UpdatePassword()
        {
            if (!IsBusy)
                await Shell.Current.GoToAsync($"{nameof(UpdatePassword)}");
        }

    }
}
