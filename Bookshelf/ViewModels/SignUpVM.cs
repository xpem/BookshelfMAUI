using Bookshelf.Utils;
using CommunityToolkit.Mvvm.Input;
using Models.Responses;
using Services.User;
using System.Windows.Input;

namespace Bookshelf.ViewModels
{
    public partial class SignUpVM(IUserService userBLL) : ViewModelBase
    {

        string name, email;

        public string Name { get => name; set { if (name != value) { SetProperty(ref (name), value); } } }

        public string Email { get => email; set { if (email != value) { SetProperty(ref (email), value); } } }

        string password;

        public string Password { get => password; set { if (password != value) { SetProperty(ref (password), value); } } }

        string confirmPassword;

        public string ConfirmPassword { get => confirmPassword; set { if (confirmPassword != value) { SetProperty(ref (confirmPassword), value); } } }

        /// <summary>
        /// returns what has to be corrected, or null when everything is valid
        /// </summary>
        private string GetInvalidField()
        {
            if (string.IsNullOrWhiteSpace(Name))
                return "Digite seu nome";

            if (string.IsNullOrWhiteSpace(Email) || !Validations.ValidateEmail(Email.Trim()))
                return "Digite um email válido";

            if (string.IsNullOrEmpty(Password) || Password.Length < 4)
                return "A senha deve ter pelo menos 4 caracteres";

            if (Password != ConfirmPassword)
                return "A confirmação está diferente da senha";

            return null;
        }

        [RelayCommand]
        private async Task SignUp()
        {
            string invalidField = GetInvalidField();

            if (invalidField is not null)
            {
                await ShowMessageAsync(invalidField);
                return;
            }

            if (!IsOn)
            {
                await ShowMessageAsync("Sem conexão com a internet");
                return;
            }

            IsBusy = true;

            try
            {
                ServiceResponse resp = await userBLL.AddUser(Name, Email, Password);

                if (!resp.Success)
                {
                    await ShowMessageAsync(resp.ErrorCode switch
                    {
                        ErrorCodeTypes.ExistingObject => "Já existe uma conta com esse email",
                        ErrorCodeTypes.InvalidObject => "O servidor recusou os dados. Confira-os e verifique se o email já tem uma conta.",
                        ErrorCodeTypes.ServerUnavaliable => "Servidor indisponível. Tente novamente mais tarde.",
                        _ => "Não foi possível cadastrar o usuário!"
                    });
                    return;
                }

                await ShowMessageAsync("Usuário cadastrado!");

                await Shell.Current.GoToAsync("..", new ShellNavigationQueryParameters { { nameof(SignInVM.Email), Email.Trim() } });
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(SignUpVM), ex.ToString());

                await ShowMessageAsync(ex switch
                {
                    //the server may have created the account before the time ran out
                    TaskCanceledException => "O servidor demorou para responder. Tente acessar com essa conta antes de cadastrar de novo.",
                    HttpRequestException => "Não foi possível acessar o servidor. Tente novamente mais tarde.",
                    _ => "Ocorreu um erro ao cadastrar."
                });
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
