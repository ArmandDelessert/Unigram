//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Telegram.Common;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.ViewModels.Chats;
using Telegram.ViewModels.Gallery;
using Telegram.Views;
using Windows.UI.Xaml;

namespace Telegram.ViewModels.News
{
    /// <summary>
    /// The delegate of one feed entry's message. One per entry rather than per page: the feed mixes
    /// chats, and the base class takes the download rules and link sources from <see cref="Chat"/>,
    /// while every action reports the entry's recommendation along with it.
    /// </summary>
    public partial class NewsMessageDelegate : MessageDelegate
    {
        private readonly NewsViewModel _viewModel;
        private readonly NewsFeedEntry _entry;
        private readonly Chat _chat;

        public NewsMessageDelegate(NewsViewModel viewModel, NewsFeedEntry entry, Chat chat)
            : base(viewModel)
        {
            _viewModel = viewModel;
            _entry = entry;
            _chat = chat;
        }

        public override Chat Chat => _chat;

        public void SendEvent(MessageViewModel message, NewsfeedAction action)
        {
            _viewModel.SendEvent(_entry, message.ChatId, message.Id, action);
        }

        public override void OpenWebPage(MessageViewModel message)
        {
            if (message.Content is not MessageText text || text.LinkPreview == null)
            {
                return;
            }

            if (text.LinkPreview.InstantViewVersion != 0)
            {
                SendEvent(message, new NewsfeedActionOpenInstantView());
                NavigationService.NavigateToInstant(text.LinkPreview.Url);
            }
            else
            {
                SendEvent(message, new NewsfeedActionOpenLink(false));
                MessageHelper.OpenUrl(ClientService, NavigationService, text.LinkPreview.Url, !text.LinkPreview.SkipConfirmation, new OpenUrlSourceChat(message.ChatId, message.SenderId));
            }
        }

        public override void OpenChat(long chatId, bool profile = false)
        {
            if (chatId == _chat?.Id)
            {
                _viewModel.SendEvent(_entry, _entry.Message.ChatId, _entry.Message.Id, new NewsfeedActionOpenChat());
            }

            if (profile)
            {
                NavigationService.Navigate(typeof(ProfilePage), chatId);
            }
            else
            {
                NavigationService.NavigateToChat(chatId);
            }
        }

        public override void OpenChat(long chatId, long messageId)
        {
            NavigationService.NavigateToChat(chatId, message: messageId);
        }

        public override void OpenMedia(MessageViewModel message, FrameworkElement target, double timestamp = 0)
        {
            var fileType = GetFileType(message.Content);
            if (fileType != null)
            {
                SendEvent(message, new NewsfeedActionOpenMedia(fileType));
            }

            if (message.Content is MessageAudio or MessageVoiceNote)
            {
                LifetimeService.Current.Playback.Play(target.XamlRoot, message);
            }
            else if (message.Content is MessagePhoto or MessageVideo)
            {
                OpenGallery(message, target, timestamp);
            }
        }

        private async void OpenGallery(MessageViewModel message, FrameworkElement target, double timestamp)
        {
            var response = await ClientService.SendAsync(new GetMessageProperties(message.ChatId, message.Id));
            if (response is not MessageProperties properties)
            {
                return;
            }

            GalleryViewModelBase viewModel;

            // An album browses through the chat's media, as in the chat; a single post opens alone.
            if (_entry.Item is NewsfeedItemMessageAlbum)
            {
                viewModel = new ChatGalleryViewModel(ClientService, _viewModel.StorageService, Aggregator, message.ChatId, null, message, properties);
            }
            else
            {
                viewModel = new StandaloneGalleryViewModel(ClientService, _viewModel.StorageService, Aggregator, new GalleryMessage(ClientService, message, properties));
            }

            NavigationService.ShowGallery(viewModel, target, timestamp);
        }

        private static FileType GetFileType(MessageContent content)
        {
            return content switch
            {
                MessagePhoto => new FileTypePhoto(),
                MessageVideo => new FileTypeVideo(),
                MessageAnimation => new FileTypeAnimation(),
                MessageAudio => new FileTypeAudio(),
                MessageVoiceNote => new FileTypeVoiceNote(),
                MessageVideoNote => new FileTypeVideoNote(),
                MessageDocument => new FileTypeDocument(),
                _ => null
            };
        }
    }
}
