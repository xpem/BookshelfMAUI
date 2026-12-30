using Bookshelf.Messages;
using Bookshelf.Services.Sync;
using Bookshelf.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Models.DTOs;
using Services;
using Services.Books.Interfaces;
using Services.User;
using System.Windows.Input;

namespace Bookshelf.ViewModels
{
    public partial class AppShellVM(ISyncService syncService, IBuildDbService BuildDbService, IUserService userService, IUserSessionService userSessionService, IBookService bookService) : ObservableObject
    {
        string email, name;

        public string Email { get => email; set { if (email != value) { SetProperty(ref (email), value); } } }

        public string Name { get => name; set { if (name != value) { SetProperty(ref (name), value); } } }

        /// <summary>
        /// how long signing out waits for the pending changes to be sent
        /// </summary>
        private static readonly TimeSpan LastPushTimeout = TimeSpan.FromSeconds(15);

        string signOutText = "Sair";

        /// <summary>
        /// the button is disabled by its command while signing out
        /// </summary>
        public string SignOutText { get => signOutText; set => SetProperty(ref signOutText, value); }

        public void Init()
        {
            WeakReferenceMessenger.Default.Register<AppShellVM, UserLoggedInMessage>(this, static async (r, m) => await r.ReloadUserAsync());
        }

        private Task ReloadUserAsync()
        {
            //the cached user is the one from before signing in
            userSessionService.Invalidate();
            return UserFlyoutAsync();
        }

        public async Task UserFlyoutAsync()
        {
            try
            {
                UserDTO? user = await userSessionService.GetCurrentUserAsync();

                if (user is not null)
                {
                    Name = user.Name;
                    Email = user.Email;
                }
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(AppShellVM), ex.ToString());
            }
        }

        [RelayCommand]
        private async Task SignOut()
        {
            if (!await ConfirmAsync("Deseja sair da conta? Os livros serão removidos deste aparelho e voltam quando você entrar de novo."))
                return;

            SignOutText = "Saindo...";

            try
            {
                if (!await RemoveAccountDataAsync())
                {
                    syncService.StartThread();
                    return;
                }
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(AppShellVM), ex.ToString());
                syncService.StartThread();
                await ShowAlertAsync("Não foi possível sair da conta.");
                return;
            }
            finally
            {
                SignOutText = "Sair";
            }

            try
            {
                (App.Current as App).Uid = null;
                userSessionService.Invalidate();
                Name = Email = "";
                WeakReferenceMessenger.Default.Send(new UserSignedOutMessage());

                Shell.Current.FlyoutIsPresented = false;
                await Shell.Current.GoToAsync($"//{nameof(SignIn)}");
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(AppShellVM), ex.ToString());
                await ShowAlertAsync("Você saiu da conta. Feche e abra o aplicativo para entrar de novo.");
            }
        }

        /// <summary>
        /// Returns false when the user prefers to keep the changes that could not be sent.
        /// </summary>
        private async Task<bool> RemoveAccountDataAsync()
        {
            //read from the database: with a wrong id, the pending changes would not be found, and would be lost
            UserDTO user = await userService.GetAsync();

            //last chance to send what is pending
            if (user is not null && Connectivity.NetworkAccess == NetworkAccess.Internet && await bookService.CountUnsyncedAsync(user.Id) > 0)
                await Task.WhenAny(syncService.ExecSyncAsync(), Task.Delay(LastPushTimeout));

            //a cycle still running would store data of this account after the cleaning
            await syncService.StopAsync();

            //without a user there is nothing to sign out from, and nothing is deleted
            if (user is null)
                return true;

            int unsynced = await bookService.CountUnsyncedAsync(user.Id);

            if (unsynced > 0 && !await ConfirmAsync($"{unsynced} livro(s) com alterações não enviadas ao servidor serão perdidos. Sair mesmo assim?"))
                return false;

            await BuildDbService.CleanLocalDatabase();
            return true;
        }

        private static Task<bool> ConfirmAsync(string message)
            => Application.Current.Windows[0].Page.DisplayAlertAsync("Atenção", message, "Sair", "Cancelar");

        private static Task ShowAlertAsync(string message)
            => Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", message, null, "Ok");
    }
}
