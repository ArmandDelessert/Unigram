//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Threading.Tasks;
using Telegram.Common;
using Telegram.Controls;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.Views.Authorization;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Telegram.ViewModels.Authorization
{
    public partial class AuthorizationCodeViewModel : ViewModelBase
    {
        private bool _confirmedGoBack;

        private DispatcherTimer _timer;
        private int _remaining;
        private bool _calling;

        private string _submittedCode;

        public AuthorizationCodeViewModel(IClientService clientService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(clientService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
            ResendCommand = new RelayCommand(ResendExecute, () => !IsLoading);
        }

        protected override Task OnNavigatedToAsync(object parameter, NavigationMode mode, NavigationState state)
        {
            // TDLib reports WaitCode again after a successful resend, with the new type, length
            // and timeout, and the router refreshes this page with it.
            if (ClientService.AuthorizationState is AuthorizationStateWaitCode waitCode)
            {
                IsLoading = false;

                _submittedCode = null;
                _code = string.Empty;
                RaisePropertyChanged(nameof(Code));

                CodeInfo = waitCode.CodeInfo;
                CodeLength = GetLength(waitCode.CodeInfo.Type);

                StartCountdown(waitCode.CodeInfo);
            }

            return Task.CompletedTask;
        }

        protected override void OnNavigatedFrom(NavigationState suspensionState, bool suspending)
        {
            _timer?.Stop();
        }

        public override async void NavigatingFrom(NavigatingEventArgs args)
        {
            if (ClientService.AuthorizationState is AuthorizationStateWaitCode waitCode && !_confirmedGoBack)
            {
                args.Cancel = true;

                var message = string.Format(Strings.EditNumberInfo, Common.PhoneNumber.Format(waitCode.CodeInfo.PhoneNumber));
                var title = Strings.EditNumber;

                var confirm = await ShowPopupAsync(message, title, Strings.Edit, Strings.Close);
                if (confirm == ModalPopupResult.Primary)
                {
                    ReturnToPhoneNumber();
                }
            }
        }

        private void ReturnToPhoneNumber()
        {
            _confirmedGoBack = true;

            if (NavigationService.CanGoBack)
            {
                NavigationService.GoBack();
            }
            else
            {
                NavigationService.Navigate(typeof(AuthorizationPage));
            }
        }

        private static int GetLength(AuthenticationCodeType type)
        {
            return type switch
            {
                AuthenticationCodeTypeTelegramMessage telegramMessage => telegramMessage.Length,
                AuthenticationCodeTypeSms sms => sms.Length,
                AuthenticationCodeTypeFragment fragment => fragment.Length,
                AuthenticationCodeTypeCall call => call.Length,
                _ => 0
            };
        }

        private AuthenticationCodeInfo _codeInfo;
        public AuthenticationCodeInfo CodeInfo
        {
            get => _codeInfo;
            set => Set(ref _codeInfo, value);
        }

        private int _codeLength;
        public int CodeLength
        {
            get => _codeLength;
            set => Set(ref _codeLength, value);
        }

        private string _code = string.Empty;
        public string Code
        {
            get => _code;
            set
            {
                if (Set(ref _code, value ?? string.Empty) && _codeLength > 0 && _code.Length == _codeLength && _code != _submittedCode)
                {
                    SendExecute();
                }
            }
        }

        public string PhoneNumber => _codeInfo?.PhoneNumber;

        #region Resend

        private string _resendText;
        public string ResendText
        {
            get => _resendText;
            set => Set(ref _resendText, value);
        }

        private bool _canResend;
        public bool CanResend
        {
            get => _canResend;
            set => Set(ref _canResend, value);
        }

        private void StartCountdown(AuthenticationCodeInfo codeInfo)
        {
            _timer?.Stop();
            _calling = false;

            // A code sent to the app can be resent straight away; a call or another SMS only
            // once the server's timeout has passed, and the call is then requested unasked.
            _remaining = codeInfo.NextType == null || (codeInfo.Type is AuthenticationCodeTypeTelegramMessage && codeInfo.NextType is not AuthenticationCodeTypeCall)
                ? 0
                : codeInfo.Timeout;

            if (_remaining > 0)
            {
                if (_timer == null)
                {
                    _timer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(1)
                    };
                    _timer.Tick += OnTick;
                }

                _timer.Start();
            }

            UpdateResend();
        }

        private void OnTick(object sender, object e)
        {
            _remaining--;

            if (_remaining <= 0)
            {
                _timer.Stop();

                if (_codeInfo?.NextType is AuthenticationCodeTypeCall)
                {
                    _calling = true;
                    UpdateResend();

                    ResendExecute();
                    return;
                }
            }

            UpdateResend();
        }

        private void UpdateResend()
        {
            var nextType = _codeInfo?.NextType;
            if (nextType == null)
            {
                ResendText = null;
                CanResend = false;
            }
            else if (_calling)
            {
                ResendText = Strings.Calling;
                CanResend = false;
            }
            else if (_remaining > 0)
            {
                var format = nextType switch
                {
                    AuthenticationCodeTypeCall => Strings.CallText,
                    AuthenticationCodeTypeSms or AuthenticationCodeTypeSmsWord or AuthenticationCodeTypeSmsPhrase => Strings.SmsAvailableIn,
                    _ => null
                };

                ResendText = format == null
                    ? null
                    : string.Format(format, _remaining / 60, _remaining % 60);
                CanResend = false;
            }
            else
            {
                ResendText = null;
                CanResend = true;
            }
        }

        #endregion

        public RelayCommand SendCommand { get; }
        private async void SendExecute()
        {
            if (_codeInfo == null || IsLoading)
            {
                return;
            }

            if (string.IsNullOrEmpty(_code))
            {
                if (_codeInfo.Type is AuthenticationCodeTypeFragment fragment)
                {
                    MessageHelper.OpenUrl(ClientService, NavigationService, fragment.Url);
                }
                else
                {
                    RaisePropertyChanged("SENT_CODE_INVALID");
                }

                return;
            }

            IsLoading = true;
            _submittedCode = _code;

            var response = await ClientService.SendAsync(new CheckAuthenticationCode(_code));
            if (response is Error error)
            {
                IsLoading = false;
                Logger.Error(error.Message);

                if (error.MessageEquals(ErrorType.PHONE_CODE_EMPTY) || error.MessageEquals(ErrorType.PHONE_CODE_INVALID))
                {
                    RaisePropertyChanged("SENT_CODE_INVALID");
                }
                else if (error.MessageEquals(ErrorType.PHONE_CODE_EXPIRED))
                {
                    ReturnToPhoneNumber();
                    await ShowPopupAsync(Strings.CodeExpired, Strings.AppName, Strings.OK);
                }
                else if (error.MessageEquals(ErrorType.PHONE_NUMBER_INVALID))
                {
                    ReturnToPhoneNumber();
                    await ShowPopupAsync(Strings.InvalidPhoneNumber, Strings.AppName, Strings.OK);
                }
                else if (error.MessageEquals(ErrorType.PHONE_NUMBER_BANNED))
                {
                    ReturnToPhoneNumber();
                    await ShowPopupAsync(Strings.BannedPhoneNumber, Strings.AppName, Strings.OK);
                }
                else if (error.IsFloodWait(out int retryAfter))
                {
                    await ShowPopupAsync(AlertsService.GetFloodWaitText(retryAfter), Strings.AppName, Strings.OK);
                }
                else if (error.Message == "Application update is needed to log in")
                {
                    await ShowPopupAsync(Strings.UpdateAppAlert, Strings.AppName, Strings.OK);
                }
                else if (error.Code != -1000)
                {
                    await ShowPopupAsync(error.Message, Strings.AppName, Strings.OK);
                }
            }
        }

        public RelayCommand ResendCommand { get; }
        private async void ResendExecute()
        {
            if (_codeInfo?.NextType == null)
            {
                return;
            }

            IsLoading = true;

            var response = await ClientService.SendAsync(new ResendAuthenticationCode(new ResendCodeReasonUserRequest()));
            if (response is Error error)
            {
                IsLoading = false;
                Logger.Error(error.Message);

                _calling = false;
                UpdateResend();

                if (error.IsFloodWait(out int retryAfter))
                {
                    await ShowPopupAsync(AlertsService.GetFloodWaitText(retryAfter), Strings.AppName, Strings.OK);
                }
                else if (error.Message != "SEND_CODE_UNAVAILABLE" && error.Code != -1000)
                {
                    await ShowPopupAsync(error.Message, Strings.AppName, Strings.OK);
                }
            }
        }
    }
}
