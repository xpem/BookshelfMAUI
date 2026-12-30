using Bookshelf.Messages;
using Bookshelf.Services.Sync;
using Bookshelf.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Models;

namespace Bookshelf.ViewModels
{
    public partial class FirstSyncProcessVM(ISyncService syncService) : ViewModelBase
    {
        [ObservableProperty] private double progress;

        string message = "Sincronizando...";

        public string Message { get => message; set => SetProperty(ref message, value); }

        bool hasFailed;

        /// <summary>
        /// shows the options to try again or to continue without synchronizing
        /// </summary>
        public bool HasFailed { get => hasFailed; set => SetProperty(ref hasFailed, value); }

        public async Task SynchronizingProcess()
        {
            if (IsBusy)
                return;

            IsBusy = true;
            HasFailed = false;
            Progress = 0;
            Message = "Sincronizando...";

            try
            {
                SyncStatus status = IsOn
                    ? await syncService.FirstSyncAsync(new Progress<double>(x => Progress = x))
                    : SyncStatus.ServerOff;

                switch (status)
                {
                    case SyncStatus.Sleeping:
                        await GoToMainAsync(syncImmediately: false);
                        break;
                    case SyncStatus.Unauthorized:
                        await Shell.Current.GoToAsync($"//{nameof(SignIn)}");
                        break;
                    case SyncStatus.Failed:
                        ShowFailure("Alguns dados não puderam ser sincronizados.");
                        break;
                    default:
                        ShowFailure(IsOn ? "Não foi possível acessar o servidor." : "Sem conexão com a internet.");
                        break;
                }
            }
            catch (Exception ex)
            {
                App.WriteCrashLog(nameof(FirstSyncProcessVM), ex.ToString());
                ShowFailure("Ocorreu um erro ao sincronizar.");
            }
            finally
            {
                IsBusy = false;
            }
        }

        [RelayCommand]
        private Task Retry() => SynchronizingProcess();

        /// <summary>
        /// the periodic synchronization receives what is missing
        /// </summary>
        [RelayCommand]
        private Task Continue() => GoToMainAsync(syncImmediately: true);

        private async Task GoToMainAsync(bool syncImmediately)
        {
            syncService.StartThread(syncImmediately);

            WeakReferenceMessenger.Default.Send(new UserLoggedInMessage());

            await Shell.Current.GoToAsync($"//{nameof(Main)}");
        }

        private void ShowFailure(string text)
        {
            Message = text;
            HasFailed = true;
        }
    }
}
