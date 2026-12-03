//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System.Collections.Specialized;
using Telegram.Controls.Cells;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Td.Api;
using Telegram.ViewModels.Settings;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Telegram.Views.Settings
{
    public sealed partial class SettingsSessionsPage : HostedPage
    {
        public SettingsSessionsViewModel ViewModel => DataContext as SettingsSessionsViewModel;

        public SettingsSessionsPage()
        {
            InitializeComponent();
            Transition = PageTransition.Entrance;
            Title = Strings.SessionsTitle;
        }

        protected override void OnNavigatedTo(NavigatedEventArgs e)
        {
            ViewModel.Items.CollectionChanged += OnCollectionChanged;
            ShowHideOthers(ViewModel.Items.Count > 0);
        }

        protected override void OnNavigatedFrom(NavigatedEventArgs e)
        {
            ViewModel.Items.CollectionChanged -= OnCollectionChanged;
        }

        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            ShowHideOthers(ViewModel.Items.Count > 0);
        }

        private bool _othersCollapsed = true;

        private void ShowHideOthers(bool show)
        {
            if (_othersCollapsed != show)
            {
                return;
            }

            _othersCollapsed = !show;
            CurrentHeader.Footer = show ? Strings.ClearOtherSessionsHelp : string.Empty;
            TerminateAll.Visibility = show
                ? Visibility.Visible
                : Visibility.Collapsed;
            Footer.Visibility = show
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.Terminate(e.ClickedItem as Session);
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            if (args.ItemContainer.ContentTemplateRoot is SessionCell cell)
            {
                cell.UpdateSession(args.Item as Session);
                args.Handled = true;
            }
        }
    }
}
