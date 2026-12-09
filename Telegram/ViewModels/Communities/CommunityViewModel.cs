//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Collections;
using Telegram.Common;
using Telegram.Controls;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.Views.Popups;
using Windows.UI.Xaml.Navigation;

namespace Telegram.ViewModels.Communities
{
    public partial class CommunityViewModel : ViewModelBase, IHandle, IIncrementalCollectionOwner
    {
        private const int MessagesLimit = 50;

        private long _communityId;

        private readonly DebouncedProperty<string> _query;
        private string _nextOffset;
        private int _searchVersion;

        public CommunityViewModel(IClientService clientService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(clientService, settingsService, aggregator)
        {
            _query = new DebouncedProperty<string>(Constants.TypingTimeout, UpdateQuery);

            Sections = new ObservableCollection<KeyedList<string, object>>();
            SearchResults = new IncrementalCollection<Message>(this);
            SearchResults.HasMoreItems = false;
        }

        public ObservableCollection<KeyedList<string, object>> Sections { get; }

        public IncrementalCollection<Message> SearchResults { get; }

        private bool _isSearching;
        public bool IsSearching
        {
            get => _isSearching;
            private set => Set(ref _isSearching, value);
        }

        public string Query
        {
            get => _query;
            set
            {
                IsSearching = !string.IsNullOrEmpty(value);
                _query.Set(value);
            }
        }

        private void UpdateQuery(string query)
        {
            _searchVersion++;
            _nextOffset = null;

            if (string.IsNullOrEmpty(query))
            {
                SearchResults.HasMoreItems = false;
                SearchResults.Clear();
            }
            else
            {
                SearchResults.Restart();
            }
        }

        public async Task<IncrementalLoadResult> LoadMoreItemsAsync(uint count)
        {
            var query = _query.Value;
            if (string.IsNullOrEmpty(query))
            {
                return new IncrementalLoadResult(0, false);
            }

            var version = _searchVersion;

            var response = await ClientService.SendAsync(new SearchMessages(null, query, _nextOffset ?? string.Empty, MessagesLimit, null, new SearchMessagesChatTypeFilterCommunity(_communityId), 0, 0));

            // The collection drops a stale result too, but only after these rows were added here.
            if (response is FoundMessages messages && version == _searchVersion)
            {
                _nextOffset = string.IsNullOrEmpty(messages.NextOffset) ? null : messages.NextOffset;
                SearchResults.AddRange(messages.Messages);

                return new IncrementalLoadResult((uint)messages.Messages.Count, _nextOffset != null);
            }

            return new IncrementalLoadResult(0, false);
        }

        public void OpenMessage(Message message)
        {
            NavigationService.HidePopup(typeof(CommunityPopup));
            NavigationService.NavigateToChat(message.ChatId, message: message.Id);
        }

        private Community _community;
        public Community Community
        {
            get => _community;
            private set => Set(ref _community, value);
        }

        private CommunityFullInfo _fullInfo;
        public CommunityFullInfo FullInfo
        {
            get => _fullInfo;
            private set => Set(ref _fullInfo, value);
        }

        private bool _areChatsCollapsed;
        public bool AreChatsCollapsed
        {
            get => _areChatsCollapsed;
            set
            {
                if (Set(ref _areChatsCollapsed, value) && _community != null && _community.AreChatsCollapsed != value)
                {
                    ClientService.Send(new ToggleCommunityAreChatsCollapsed(_communityId, value));
                }
            }
        }

        protected override async Task OnNavigatedToAsync(object parameter, NavigationMode mode, NavigationState state)
        {
            if (parameter is not long communityId || !ClientService.TryGetCommunity(communityId, out Community community))
            {
                return;
            }

            _communityId = communityId;

            UpdateCommunity(community);

            if (ClientService.TryGetCommunityFull(communityId, out CommunityFullInfo cached))
            {
                UpdateFullInfo(cached);
            }

            if (community.HaveAccess)
            {
                var response = await ClientService.SendAsync(new GetCommunityFullInfo(communityId));
                if (response is CommunityFullInfo fullInfo)
                {
                    UpdateFullInfo(fullInfo);
                }
            }
        }

        public override void Subscribe()
        {
            Aggregator.Subscribe<UpdateCommunity>(this, Handle)
                .Subscribe<UpdateCommunityFullInfo>(Handle);
        }

        public void Handle(UpdateCommunity update)
        {
            if (update.Community.Id == _communityId)
            {
                BeginOnUIThread(() => UpdateCommunity(update.Community));
            }
        }

        public void Handle(UpdateCommunityFullInfo update)
        {
            if (update.CommunityId == _communityId)
            {
                BeginOnUIThread(() => UpdateFullInfo(update.CommunityFullInfo));
            }
        }

        private void UpdateCommunity(Community community)
        {
            Community = community;

            _areChatsCollapsed = community.AreChatsCollapsed;
            RaisePropertyChanged(nameof(AreChatsCollapsed));
        }

        private void UpdateFullInfo(CommunityFullInfo fullInfo)
        {
            FullInfo = fullInfo;
            UpdateSections();
        }

        private void UpdateSections()
        {
            var fullInfo = _fullInfo;
            if (fullInfo == null)
            {
                return;
            }

            var joined = new List<CommunityChat>();
            var canView = new List<CommunityChat>();
            var canSendJoinRequest = new List<CommunityChat>();
            var hidden = new List<CommunityChat>();

            foreach (var communityChat in fullInfo.Chats)
            {
                var list = communityChat.GetCommunityChatType(ClientService) switch
                {
                    CommunityChatType.Joined => joined,
                    CommunityChatType.CanView => canView,
                    CommunityChatType.CanSendJoinRequest => canSendJoinRequest,
                    _ => hidden
                };

                list.Add(communityChat);
            }

            // The sections rarely change while the popup is open, so they are rebuilt whole.
            Sections.Clear();
            AddSection(Strings.CommunitySectionChatsYouAreIn, joined);
            AddSection(Strings.CommunitySectionChatsYouCanView, canView);
            AddSection(Strings.CommunitySectionChatsYouCanRequestToJoin, canSendJoinRequest);
            AddSection(Strings.CommunitySectionHiddenChats, hidden);
        }

        private void AddSection(string title, List<CommunityChat> chats)
        {
            if (chats.Count == 0)
            {
                return;
            }

            // Chats in the chat list come first, in the chat list's order; the rest keep the
            // community's own order, which OrderByDescending preserves because it is stable.
            var main = new ChatListMain();
            var section = new KeyedList<string, object>(title);

            foreach (var chat in chats.OrderByDescending(x => ClientService.GetChat(x.ChatId).GetOrder(main)))
            {
                section.Add(chat);
            }

            Sections.Add(section);
        }

        public bool IsChannel(CommunityChat communityChat)
        {
            return ClientService.TryGetChat(communityChat.ChatId, out Chat chat)
                && chat.Type is ChatTypeSupergroup { IsChannel: true };
        }

        public bool IsBot(CommunityChat communityChat)
        {
            return ClientService.TryGetChat(communityChat.ChatId, out Chat chat)
                && ClientService.TryGetUser(chat, out User user)
                && user.Type is UserTypeBot;
        }

        public async void Open(CommunityChat communityChat)
        {
            if (!ClientService.TryGetChat(communityChat.ChatId, out Chat chat))
            {
                return;
            }

            var type = communityChat.GetCommunityChatType(ClientService);
            if (type == CommunityChatType.Hidden)
            {
                ShowToast(IsChannel(communityChat)
                    ? Strings.CommunityHiddenChannelUnavailable
                    : Strings.CommunityHiddenGroupUnavailable);
            }
            else if (type == CommunityChatType.CanSendJoinRequest)
            {
                var channel = IsChannel(communityChat);

                var confirm = await ShowPopupAsync(channel
                    ? Strings.RequestToJoinChannelDescription
                    : Strings.RequestToJoinGroupDescription, chat.Title, channel
                    ? Strings.RequestToJoinChannel
                    : Strings.RequestToJoinGroup, Strings.Cancel);

                if (confirm != ModalPopupResult.Primary)
                {
                    return;
                }

                var response = await ClientService.SendAsync(new JoinChat(chat.Id));
                if (response is ChatJoinResultSuccess)
                {
                    UpdateSections();
                }

                MessageHelper.HandleChatJoinResult(ClientService, NavigationService, chat.Id, channel, response);
            }
            else
            {
                NavigationService.HidePopup(typeof(CommunityPopup));
                NavigationService.NavigateToChat(chat);
            }
        }

        public bool CanRemove(CommunityChat communityChat)
        {
            if (_community == null || !ClientService.TryGetChat(communityChat.ChatId, out Chat chat))
            {
                return false;
            }
            else if (_community.CanEditChatList())
            {
                return true;
            }
            else if (ClientService.TryGetSupergroup(chat, out Supergroup supergroup))
            {
                return supergroup.Status is ChatMemberStatusCreator;
            }
            else if (ClientService.TryGetUser(chat, out User user))
            {
                return user.Type is UserTypeBot { CanBeEdited: true };
            }

            return false;
        }

        public async void Remove(CommunityChat communityChat)
        {
            var message = IsBot(communityChat)
                ? Strings.CommunityMenuRemoveBotFromCommunityConfirm
                : IsChannel(communityChat)
                ? Strings.CommunityMenuRemoveChannelFromCommunityConfirm
                : Strings.CommunityMenuRemoveGroupFromCommunityConfirm;

            var confirm = await ShowPopupAsync(message, Strings.CommunityMenuRemoveFromCommunity, Strings.Remove, Strings.Cancel, destructive: true);
            if (confirm != ModalPopupResult.Primary)
            {
                return;
            }

            var response = await ClientService.SendAsync(new RemoveCommunityChat(_communityId, communityChat.ChatId));
            if (response is Error error)
            {
                ShowToast(error);
            }
        }
    }
}
