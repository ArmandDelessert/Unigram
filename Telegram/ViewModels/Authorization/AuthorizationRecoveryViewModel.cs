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
using Telegram.Views.Settings.Password;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Telegram.ViewModels.Authorization
{
    public partial class AuthorizationRecoveryViewModel : ViewModelBase
    {
        private AuthorizationStateWaitPassword _parameters;

        public AuthorizationRecoveryViewModel(IClientService clientService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(clientService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
        }

        protected override Task OnNavigatedToAsync(object parameter, NavigationMode mode, NavigationState state)
        {
            if (ClientService.AuthorizationState is AuthorizationStateWaitPassword waitPassword)
            {
                IsLoading = false;

                _parameters = waitPassword;
                RecoveryEmailAddressPattern = waitPassword.RecoveryEmailAddressPattern;
            }

            return Task.CompletedTask;
        }

        private string _recoveryEmailAddressPattern;
        public string RecoveryEmailAddressPattern
        {
            get => _recoveryEmailAddressPattern;
            set => Set(ref _recoveryEmailAddressPattern, value);
        }

        private string _recoveryCode;
        public string RecoveryCode
        {
            get => _recoveryCode;
            set => Set(ref _recoveryCode, value);
        }

        public RelayCommand SendCommand { get; }
        private async void SendExecute()
        {
            var code = _recoveryCode?.Trim();
            if (string.IsNullOrEmpty(code))
            {
                RaisePropertyChanged("RECOVERY_CODE_INVALID");
                return;
            }

            if (_parameters?.HasPassportData == true)
            {
                var confirm = await ShowPopupAsync(Strings.TurnPasswordOffPassport, Strings.AppName, Strings.Continue, Strings.Cancel);
                if (confirm != ModalPopupResult.Primary)
                {
                    return;
                }
            }

            IsLoading = true;

            // The code is checked before asking for a new password, so a mistyped code does not
            // send the user through two popups first.
            var response = await ClientService.SendAsync(new CheckAuthenticationPasswordRecoveryCode(code));
            if (response is Error error)
            {
                IsLoading = false;
                await HandleErrorAsync(error);
                return;
            }

            IsLoading = false;

            var password = new SettingsPasswordCreatePopup(true);
            if (ModalPopupResult.Primary != await ShowPopupAsync(password))
            {
                return;
            }

            var newPassword = password.Password ?? string.Empty;
            var newHint = string.Empty;

            // Skipping the new password removes two-step verification, and a hint means nothing then.
            if (newPassword.Length > 0)
            {
                var hint = new SettingsPasswordHintPopup(null, null, newPassword);
                if (ModalPopupResult.Primary != await ShowPopupAsync(hint))
                {
                    return;
                }

                newHint = hint.Hint ?? string.Empty;
            }

            IsLoading = true;

            response = await ClientService.SendAsync(new RecoverAuthenticationPassword(code, newPassword, newHint));
            if (response is Error recoverError)
            {
                IsLoading = false;
                await HandleErrorAsync(recoverError);
            }
            else
            {
                // Skip never asks for confirmation, so this is where the user learns the password is gone.
                await ShowPopupAsync(newPassword.Length > 0 ? Strings.YourPasswordChangedSuccessText : Strings.YourPasswordReset, Strings.TwoStepVerification, Strings.Continue);
            }
        }

        private async Task HandleErrorAsync(Error error)
        {
            Logger.Error(error.Message);

            if (error.MessageEquals(ErrorType.CODE_INVALID) || error.MessageEquals(ErrorType.CODE_EMPTY) || error.Message == "Invalid recovery code")
            {
                RecoveryCode = string.Empty;
                RaisePropertyChanged("RECOVERY_CODE_INVALID");
            }
            else if (error.MessageEquals(ErrorType.PASSWORD_RECOVERY_EXPIRED) || error.MessageEquals(ErrorType.PASSWORD_RECOVERY_NA))
            {
                NavigationService.Navigate(typeof(AuthorizationPasswordPage));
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

        public async void Trouble()
        {
            var confirm = await ShowPopupAsync(Strings.RestoreEmailTroubleText, Strings.RestorePasswordNoEmailTitle, Strings.OK, Strings.ResetAccount);
            if (confirm == ModalPopupResult.Primary)
            {
                NavigationService.Navigate(typeof(AuthorizationPasswordPage), true);
            }
            else if (confirm == ModalPopupResult.Secondary)
            {
                AuthorizationPasswordViewModel.ResetAccount(this);
            }
        }
    }
}
