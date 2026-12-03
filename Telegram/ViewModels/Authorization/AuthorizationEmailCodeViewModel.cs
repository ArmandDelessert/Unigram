//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System.Threading.Tasks;
using Telegram.Common;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Windows.UI.Xaml.Navigation;

namespace Telegram.ViewModels.Authorization
{
    public partial class AuthorizationEmailCodeViewModel : ViewModelBase
    {
        public AuthorizationEmailCodeViewModel(IClientService clientService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(clientService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
        }

        protected override Task OnNavigatedToAsync(object parameter, NavigationMode mode, NavigationState state)
        {
            if (ClientService.AuthorizationState is AuthorizationStateWaitEmailCode waitEmailCode)
            {
                IsLoading = false;

                _submittedCode = null;
                CodeInfo = waitEmailCode.CodeInfo;
            }

            return Task.CompletedTask;
        }

        /*NextPhoneNumberAuthorizationDate
        {
            [MethodImpl(MethodImplOptions.InternalCall)]
            get;
            [MethodImpl(MethodImplOptions.InternalCall)]
            [param: In]
            set;
        }

        //
        // Summary:
        //     Information about the sent authentication code.
        public extern EmailAddressAuthenticationCodeInfo*/

        private int _nextPhoneNumberAuthorizationDate;
        public int NextPhoneNumberAuthorizationDate
        {
            get => _nextPhoneNumberAuthorizationDate;
            set => Set(ref _nextPhoneNumberAuthorizationDate, value);
        }

        private EmailAddressAuthenticationCodeInfo _codeInfo;
        public EmailAddressAuthenticationCodeInfo CodeInfo
        {
            get => _codeInfo;
            set => Set(ref _codeInfo, value);
        }

        private string _submittedCode;

        private string _code = string.Empty;
        public string Code
        {
            get => _code;
            set
            {
                if (Set(ref _code, value ?? string.Empty) && _codeInfo?.Length > 0 && _code.Length == _codeInfo.Length && _code != _submittedCode)
                {
                    SendExecute();
                }
            }
        }

        public string EmailAddressPattern => _codeInfo?.EmailAddressPattern;

        public RelayCommand SendCommand { get; }
        private async void SendExecute()
        {
            if (_codeInfo == null || IsLoading)
            {
                return;
            }

            if (string.IsNullOrEmpty(_code))
            {
                RaisePropertyChanged("CODE_INVALID");
                return;
            }

            IsLoading = true;
            _submittedCode = _code;

            var response = await ClientService.SendAsync(new CheckAuthenticationEmailCode(new EmailAddressAuthenticationCode(_code)));
            if (response is Error error)
            {
                IsLoading = false;
                Logger.Error(error.Message);

                if (error.MessageEquals(ErrorType.EMAIL_VERIFY_EXPIRED))
                {
                    await ShowPopupAsync(Strings.CodeExpired, Strings.RestorePasswordNoEmailTitle, Strings.OK);
                }
                else if (error.Message.Contains("CODE_INVALID") || error.Message.Contains("CODE_EMPTY"))
                {
                    RaisePropertyChanged("CODE_INVALID");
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
    }
}