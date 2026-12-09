//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Telegram.Common;
using Telegram.Controls;
using Telegram.Controls.Cells;
using Telegram.Controls.Media;
using Telegram.Converters;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.ViewModels.Communities;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Telegram.Views.Popups
{
    public sealed partial class CommunityPopup : ModalPopup
    {
        public CommunityViewModel ViewModel => DataContext as CommunityViewModel;

        private static readonly ChatList _chatListMain = new ChatListMain();

        public CommunityPopup()
        {
            InitializeComponent();

            PrimaryButtonText = Strings.OK;

            Closing += OnClosing;
        }

        private void OnClosing(ModalPopup sender, ModalPopupClosingEventArgs args)
        {
            // Escape reaches the popup as a dismissal before the search box sees the key, so
            // the first one leaves search rather than the popup.
            if (args.Result == ModalPopupResult.None && SearchRoot?.Visibility == Visibility.Visible)
            {
                args.Cancel = true;
                CloseSearch();
            }
        }

        #region Binding

        private ProfilePictureSource ConvertPhoto(Community community)
        {
            return community == null ? null : ProfilePictureSource.Community(ViewModel.ClientService, community);
        }

        private string ConvertName(Community community)
        {
            return community?.Name ?? string.Empty;
        }

        #endregion

        #region Chats

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is CommunityChat communityChat)
            {
                ViewModel.Open(communityChat);
            }
        }

        private void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.ItemContainer == null)
            {
                args.ItemContainer = new TextListViewItem();
                args.ItemContainer.Style = sender.ItemContainerStyle;
                args.ItemContainer.ContentTemplate = sender.ItemTemplate;
                args.ItemContainer.ContextRequested += OnContextRequested;
            }

            args.IsContainerPrepared = true;
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var clientService = ViewModel.ClientService;

            if (args.ItemContainer.ContentTemplateRoot is ChatCell content && args.Item is CommunityChat communityChat && clientService.TryGetChat(communityChat.ChatId, out Chat chat))
            {
                if (communityChat.GetCommunityChatType(clientService) == CommunityChatType.Joined)
                {
                    content.UpdateChat(clientService, chat, _chatListMain);
                }
                else
                {
                    content.UpdateChatWithSubtitle(clientService, chat, GetSubtitle(clientService, chat));
                }
            }

            args.Handled = true;
        }

        private static string GetSubtitle(IClientService clientService, Chat chat)
        {
            if (clientService.TryGetSupergroup(chat, out Supergroup supergroup))
            {
                return Locale.Declension(supergroup.IsChannel ? Strings.R.Subscribers : Strings.R.Members, supergroup.MemberCount);
            }
            else if (clientService.TryGetUser(chat, out User user) && user.Type is UserTypeBot typeBot)
            {
                return LastSeenConverter.GetLabel(user, typeBot);
            }

            return string.Empty;
        }

        private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            if (ScrollingHost.ItemFromContainer(sender) is not CommunityChat communityChat || !ViewModel.CanRemove(communityChat))
            {
                return;
            }

            var flyout = new MenuFlyout();
            flyout.CreateFlyoutItem(ViewModel.Remove, communityChat, Strings.CommunityMenuRemoveFromCommunity, Icons.Dismiss, destructive: true);
            flyout.ShowAt(sender, args);
        }

        #endregion

        #region Search

        private void Search_Click(object sender, RoutedEventArgs e)
        {
            FindName(nameof(SearchRoot));

            TitleRoot.Visibility = Visibility.Collapsed;
            SearchRoot.Visibility = Visibility.Visible;
            SearchField.Focus(FocusState.Keyboard);
        }

        private void SearchBack_Click(object sender, RoutedEventArgs e)
        {
            CloseSearch();
        }

        private void CloseSearch()
        {
            ViewModel.Query = string.Empty;

            SearchRoot.Visibility = Visibility.Collapsed;
            TitleRoot.Visibility = Visibility.Visible;
        }

        private void OnSearchItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is Message message)
            {
                // Opening hides the popup, which OnClosing would otherwise turn into leaving search.
                CloseSearch();
                ViewModel.OpenMessage(message);
            }
        }

        private void OnSearchContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            if (args.Phase == 0)
            {
                args.RegisterUpdateCallback(2, OnSearchContainerContentChanging);
            }
            else if (args.ItemContainer.ContentTemplateRoot is ChatCell content && args.Item is Message message)
            {
                content.UpdateMessage(ViewModel.ClientService, message, false);
            }

            args.Handled = true;
        }

        #endregion
    }
}
