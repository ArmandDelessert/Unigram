//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Telegram.Common;
using Telegram.Controls;
using Telegram.Navigation.Services;
using Telegram.ViewModels.Authorization;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Telegram.Views.Authorization
{
    public sealed partial class AuthorizationRegistrationPage : CorePage
    {
        public AuthorizationRegistrationViewModel ViewModel => DataContext as AuthorizationRegistrationViewModel;

        public AuthorizationRegistrationPage()
        {
            InitializeComponent();
            InitializeTermsLabel();
        }

        // The string marks the link with a pair of asterisks.
        private void InitializeTermsLabel()
        {
            var text = Strings.TermsOfServiceLogin;
            var start = text.IndexOf('*');
            var end = text.LastIndexOf('*');

            if (start < 0 || end <= start)
            {
                TermsLabel.Text = text.Replace("*", string.Empty);
                return;
            }

            var link = new Hyperlink();
            link.Inlines.Add(new Run { Text = text.Substring(start + 1, end - start - 1) });
            link.Click += Terms_Click;

            TermsLabel.Inlines.Add(new Run { Text = text.Substring(0, start) });
            TermsLabel.Inlines.Add(link);
            TermsLabel.Inlines.Add(new Run { Text = text.Substring(end + 1) });
        }

        private void Terms_Click(Hyperlink sender, HyperlinkClickEventArgs args)
        {
            ViewModel.ShowTerms();
        }

        protected override void OnNavigatedTo(NavigatedEventArgs e)
        {
            ViewModel.Window.SetTitleBar(TitleBar);
            ViewModel.PropertyChanged += OnPropertyChanged;
        }

        protected override void OnNavigatedFrom(NavigatedEventArgs e)
        {
            ViewModel.Window.SetTitleBar(null);
            ViewModel.PropertyChanged -= OnPropertyChanged;
        }

        protected override void OnLayoutMetricsChanged(SystemOverlayMetrics metrics)
        {
            Back.HorizontalAlignment = metrics.LeftInset > 0
                ? HorizontalAlignment.Right
                : HorizontalAlignment.Left;
        }

        private void OnPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "FIRSTNAME_INVALID":
                    VisualUtilities.ShakeView(PrimaryInput);
                    break;
                case "LASTNAME_INVALID":
                    VisualUtilities.ShakeView(SecondaryInput);
                    break;
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PrimaryInput.Focus(FocusState.Keyboard);
        }

        private void PrimaryInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                if (sender == PrimaryInput)
                {
                    SecondaryInput.Focus(FocusState.Keyboard);
                }
                else
                {
                    ViewModel.SendCommand.Execute(null);
                }

                e.Handled = true;
            }
        }
    }
}
