//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System.Threading.Tasks;
using Telegram.Common;
using Telegram.Controls;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.Views.Authorization;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Telegram.ViewModels.Authorization
{
    public partial class AuthorizationRegistrationViewModel : ViewModelBase
    {
        public AuthorizationRegistrationViewModel(IClientService clientService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(clientService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
        }

        protected override Task OnNavigatedToAsync(object parameter, NavigationMode mode, NavigationState state)
        {
            if (ClientService.AuthorizationState is AuthorizationStateWaitRegistration waitRegistration)
            {
                IsLoading = false;
                TermsOfService = waitRegistration.TermsOfService;
            }

            return Task.CompletedTask;
        }

        private TermsOfService _termsOfService;
        public TermsOfService TermsOfService
        {
            get => _termsOfService;
            set => Set(ref _termsOfService, value);
        }

        private string _firstName;
        public string FirstName
        {
            get => _firstName;
            set => Set(ref _firstName, value);
        }

        private string _lastName;
        public string LastName
        {
            get => _lastName;
            set => Set(ref _lastName, value);
        }

        public async void ShowTerms()
        {
            if (_termsOfService != null)
            {
                await ShowPopupAsync(_termsOfService.Text, Strings.TermsOfService, Strings.OK);
            }
        }

        // The server asks for the terms to be shown before sign-up only when ShowPopup is set;
        // otherwise the link under the button is enough. Declining explains why it is needed and
        // stays on this step: nothing is logged out.
        private async Task<bool> AcceptTermsAsync()
        {
            if (_termsOfService == null || !_termsOfService.ShowPopup)
            {
                return true;
            }

            var confirm = await ShowPopupAsync(_termsOfService.Text, Strings.TermsOfService, Strings.SignUp, Strings.Decline);
            if (confirm != ModalPopupResult.Primary)
            {
                var sorry = await ShowPopupAsync(Strings.TosDecline, Strings.TermsOfService, Strings.SignUp, Strings.Decline);
                if (sorry != ModalPopupResult.Primary)
                {
                    return false;
                }
            }

            if (_termsOfService.MinUserAge > 0)
            {
                var age = await ShowPopupAsync(string.Format(Strings.TosAgeText, _termsOfService.MinUserAge), Strings.TosAgeTitle, Strings.Agree, Strings.Cancel);
                if (age != ModalPopupResult.Primary)
                {
                    return false;
                }
            }

            return true;
        }

        public RelayCommand SendCommand { get; }
        private async void SendExecute()
        {
            if (IsLoading)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(_firstName))
            {
                RaisePropertyChanged("FIRSTNAME_INVALID");
                return;
            }

            var accepted = await AcceptTermsAsync();
            if (!accepted)
            {
                return;
            }

            IsLoading = true;

            var response = await ClientService.SendAsync(new RegisterUser(_firstName.Trim(), _lastName?.Trim() ?? string.Empty, false));
            if (response is Error error)
            {
                IsLoading = false;
                Logger.Error(error.Message);

                if (error.MessageEquals(ErrorType.FIRSTNAME_INVALID) || error.Message == "First name must be non-empty")
                {
                    RaisePropertyChanged("FIRSTNAME_INVALID");
                }
                else if (error.MessageEquals(ErrorType.LASTNAME_INVALID))
                {
                    RaisePropertyChanged("LASTNAME_INVALID");
                }
                else if (error.MessageEquals(ErrorType.PHONE_NUMBER_FLOOD))
                {
                    await ShowPopupAsync(Strings.PhoneNumberFlood, Strings.AppName, Strings.OK);
                }
                else if (error.MessageEquals(ErrorType.PHONE_NUMBER_INVALID)
                    || error.MessageEquals(ErrorType.PHONE_NUMBER_BANNED)
                    || error.MessageEquals(ErrorType.PHONE_NUMBER_OCCUPIED))
                {
                    ReturnToPhoneNumber();
                    await ShowPopupAsync(error.MessageEquals(ErrorType.PHONE_NUMBER_BANNED) ? Strings.BannedPhoneNumber : Strings.InvalidPhoneNumber, Strings.AppName, Strings.OK);
                }
                else if (error.MessageEquals(ErrorType.PHONE_CODE_EXPIRED)
                    || error.MessageEquals(ErrorType.PHONE_CODE_EMPTY)
                    || error.MessageEquals(ErrorType.PHONE_CODE_INVALID))
                {
                    ReturnToPhoneNumber();
                    await ShowPopupAsync(error.MessageEquals(ErrorType.PHONE_CODE_EXPIRED) ? Strings.CodeExpired : Strings.InvalidCode, Strings.AppName, Strings.OK);
                }
                else if (error.IsFloodWait(out int retryAfter))
                {
                    await ShowPopupAsync(AlertsService.GetFloodWaitText(retryAfter), Strings.AppName, Strings.OK);
                }
                else if (error.Code != -1000)
                {
                    await ShowPopupAsync(error.Message, Strings.AppName, Strings.OK);
                }
            }
        }

        private void ReturnToPhoneNumber()
        {
            if (NavigationService.CanGoBack)
            {
                NavigationService.GoBack();
            }
            else
            {
                NavigationService.Navigate(typeof(AuthorizationPage));
            }
        }
    }
}
