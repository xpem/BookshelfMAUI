using Bookshelf.Messages;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace Bookshelf.ViewModels
{
    public partial class ViewModelBase : ObservableObject
    {

        bool isBusy;

        public bool IsBusy
        {
            get => isBusy; set
            {
                if (isBusy != value)
                {
                    SetProperty(ref (isBusy), value);
                    OnPropertyChanged(nameof(IsNotBusy));
                }
            }
        }

        public bool IsNotBusy => !isBusy;

        /// <summary>
        /// call when the page appears: from then on, ClearAccountData is called when the user signs out
        /// </summary>
        protected void ClearWhenSignedOut()
        {
            if (!WeakReferenceMessenger.Default.IsRegistered<UserSignedOutMessage>(this))
                WeakReferenceMessenger.Default.Register<ViewModelBase, UserSignedOutMessage>(this, static (vm, _) => vm.ClearAccountData());
        }

        protected virtual void ClearAccountData() { }

        protected static Task ShowMessageAsync(string message)
            => Application.Current.Windows[0].Page.DisplayAlertAsync("Aviso", message, null, "Ok");

        protected static bool IsOn => Connectivity.NetworkAccess == NetworkAccess.Internet;
    }
}
