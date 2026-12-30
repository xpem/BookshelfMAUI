using Bookshelf.Utils;
using CommunityToolkit.Mvvm.Input;
using Services.User;
using System.Windows.Input;

namespace Bookshelf.ViewModels
{
    public partial class UpdatePasswordVM(IUserService userBLL) : ViewModelBase
    {

        string email;

        public string Email { get => email; set { if (email != value) { SetProperty(ref (email), value); } } }

        [RelayCommand]
        private async Task UpdatePassword()
        {
            if (string.IsNullOrWhiteSpace(Email) || !Validations.ValidateEmail(Email.Trim()))
            {
                await ShowMessageAsync("Digite um email válido");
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
                Models.Responses.ServiceResponse resp = await userBLL.RecoverPassword(Email);

                if (!resp.Success)
                {
                    await ShowMessageAsync(resp.ErrorCode == Models.Responses.ErrorCodeTypes.ServerUnavaliable
                        ? "Servidor indisponível. Tente novamente mais tarde."
                        : "Não foi possível enviar o email. Confira o endereço digitado.");
                    return;
                }

                await ShowMessageAsync("Email de alteração de senha enviado!");

                await Shell.Current.GoToAsync("..");
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(UpdatePasswordVM), ex.ToString());

                await ShowMessageAsync("Não foi possível confirmar o envio do email. Tente novamente mais tarde.");
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
