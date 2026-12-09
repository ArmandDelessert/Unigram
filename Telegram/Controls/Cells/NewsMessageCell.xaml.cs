//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Numerics;
using Telegram.Common;
using Telegram.Controls.Messages;
using Telegram.Controls.Messages.Content;
using Telegram.Converters;
using Telegram.Native.Controls;
using Telegram.Services;
using Telegram.Services.Settings;
using Telegram.Td;
using Telegram.Td.Api;
using Telegram.ViewModels;
using Telegram.ViewModels.News;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls.Cells
{
    public sealed partial class NewsMessageCell : ControlEx
    {
        private NewsViewModel _viewModel;
        private MessageContentRecyclePool _contentRecyclePool;
        private NewsFeedEntry _entry;
        private NewsLayout _layout;

        private NewsFeedEntry _rendered;
        private NewsLayout _renderedLayout;

        // The message the expanded parts show, null while they show nothing.
        private MessageViewModel _message;

        // The row's top in the viewport when a layout switch was captured.
        private bool _captured;
        private double _capturedTop;
        private bool _animated;

        // Translation exists on the visual only once enabled; until then it can be neither stopped
        // nor written.
        private bool _translationEnabled;

        // The list's container, which draws the card: the switch moves it, not this, so the card
        // and its content travel together.
        private UIElement _host;

        private ThumbnailController _thumbnailController;
        private long _thumbnailToken;
        private int _thumbnailWidth;
        private int _thumbnailHeight;

        private const double ThumbnailDecodeSize = 96;

        // Ends the outgoing text's motion; a batch that is no longer this one finds nothing to do.
        private CompositionScopedBatch _layoutBatch;

        public NewsMessageCell()
        {
            DefaultStyleKey = typeof(NewsMessageCell);
        }

        #region InitializeComponent

        private NewsMessagePanel Panel;
        private ProfilePicture Photo;
        private TextBlock TitleLabel;
        private TextBlock DateLabel;
        private FormattedTextBlock BriefText;
        private Border ThumbnailPanel;
        private ImageBrush ThumbnailImage;
        private bool _templateApplied;

        // Expanded only, built on the first expanded render: compact rows never pay for them.
        private MessageTextBlock Message;
        private Border Media;

        protected override void OnApplyTemplate()
        {
            Panel = GetTemplateChild(nameof(Panel)) as NewsMessagePanel;
            Photo = GetTemplateChild(nameof(Photo)) as ProfilePicture;
            TitleLabel = GetTemplateChild(nameof(TitleLabel)) as TextBlock;
            DateLabel = GetTemplateChild(nameof(DateLabel)) as TextBlock;
            BriefText = GetTemplateChild(nameof(BriefText)) as FormattedTextBlock;
            ThumbnailPanel = GetTemplateChild(nameof(ThumbnailPanel)) as Border;
            ThumbnailImage = ThumbnailPanel.Background as ImageBrush;

            _thumbnailController = new ThumbnailController(ThumbnailImage);

            Panel.Photo = Photo;
            Panel.Title = TitleLabel;
            Panel.Date = DateLabel;
            Panel.Brief = BriefText;
            Panel.Thumbnail = ThumbnailPanel;

            _templateApplied = true;

            if (_entry != null)
            {
                UpdateContent();
            }
        }

        #endregion

        protected override void OnLoaded()
        {
            if (Message != null)
            {
                Message.TextEntityClick -= Message_TextEntityClick;
                Message.TextEntityClick += Message_TextEntityClick;
            }
        }

        protected override void OnUnloaded()
        {
            if (Message != null)
            {
                Message.TextEntityClick -= Message_TextEntityClick;
            }
        }

        // The search the row is a result of, marked in its text.
        private string Query => _viewModel != null && _viewModel.IsSearching
            ? _viewModel.Search.Query
            : null;

        public void UpdateEntry(NewsViewModel viewModel, MessageContentRecyclePool contentRecyclePool, NewsFeedEntry entry, NewsLayout layout)
        {
            _viewModel = viewModel;
            _contentRecyclePool = contentRecyclePool;
            _entry = entry;
            _layout = layout;

            if (_templateApplied && (_rendered != entry || _renderedLayout != layout))
            {
                UpdateContent();
            }
        }

        /// <summary>
        /// Hands the expanded content back to the pool, for a container leaving the list.
        /// </summary>
        public void Recycle()
        {
            if (_templateApplied)
            {
                StopLayoutAnimation();
                RecycleExpanded(false);

                UpdateManager.Unsubscribe(this, ref _thumbnailToken);
                _thumbnailController.Recycle();
            }

            _rendered = null;
        }

        /// <summary>
        /// Remembers where the row and its parts are, before the layout is switched.
        /// </summary>
        public void CaptureLayout(double top)
        {
            if (!_templateApplied || _rendered == null)
            {
                return;
            }

            // A switch started before the last one finished: its outgoing text goes now.
            EndLeaving();

            _captured = true;
            _capturedTop = top;

            Panel.CaptureLayout();
        }

        /// <summary>
        /// Called once the new layout is arranged, with the row's new top in the viewport. A captured
        /// row slides from its old place and moves its parts; one that was not realized before the
        /// switch fades in where it is. <paramref name="host"/> is the row's container.
        /// </summary>
        public void AnimateLayout(UIElement host, double top)
        {
            if (!_templateApplied || _rendered == null)
            {
                return;
            }

            if (_host != host)
            {
                _host = host;
                _translationEnabled = false;
            }

            _animated = true;

            var visual = ElementComposition.GetElementVisual(host);

            if (_captured)
            {
                _captured = false;

                if (!_translationEnabled)
                {
                    ElementCompositionPreview.SetIsTranslationEnabled(host, true);
                    _translationEnabled = true;
                }

                var batch = Panel.HasLeaving
                    ? visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation)
                    : null;

                var translation = visual.Compositor.CreateVector3KeyFrameAnimation();
                translation.InsertKeyFrame(0, new Vector3(0, (float)(_capturedTop - top), 0));
                translation.InsertKeyFrame(1, Vector3.Zero);
                translation.Duration = Constants.SoftAnimation;

                visual.StartAnimation("Translation", translation);

                Panel.AnimateLayout();

                if (batch != null)
                {
                    batch.End();
                    batch.Completed += OnLayoutAnimationCompleted;

                    _layoutBatch = batch;
                }
            }
            else
            {
                var opacity = visual.Compositor.CreateScalarKeyFrameAnimation();
                opacity.InsertKeyFrame(0, 0);
                opacity.InsertKeyFrame(1, 1);
                opacity.Duration = Constants.SoftAnimation;

                visual.StartAnimation("Opacity", opacity);
            }
        }

        private void OnLayoutAnimationCompleted(object sender, CompositionBatchCompletedEventArgs args)
        {
            if (sender is CompositionScopedBatch batch)
            {
                batch.Completed -= OnLayoutAnimationCompleted;
            }

            if (sender == _layoutBatch)
            {
                EndLeaving();
            }
        }

        private void EndLeaving()
        {
            _layoutBatch = null;

            // The full text and the media stay set while they leave, and are released once gone.
            Panel.EndLeaving(out UIElement text, out UIElement media);

            if (_layout != NewsLayout.Compact)
            {
                return;
            }

            if (text != null && text == Message)
            {
                Message.Clear();
            }

            if (media != null && media == Media)
            {
                ClearMedia();
            }
        }

        private void StopLayoutAnimation()
        {
            _captured = false;

            EndLeaving();
            Panel.StopLayoutAnimation();

            if (!_animated)
            {
                return;
            }

            _animated = false;

            var visual = ElementComposition.GetElementVisual(_host);

            if (_translationEnabled)
            {
                visual.StopAnimation("Translation");
                visual.Properties.InsertVector3("Translation", Vector3.Zero);
            }

            visual.StopAnimation("Opacity");
            visual.Opacity = 1;
        }

        private void UpdateContent()
        {
            var entryChanged = _rendered != _entry;
            if (entryChanged)
            {
                // A container reused mid-switch would carry the last row's motion.
                StopLayoutAnimation();
            }

            _rendered = _entry;
            _renderedLayout = _layout;

            var clientService = _viewModel.ClientService;
            var message = _entry.Message;
            var chat = clientService.GetChat(message.ChatId);
            var expanded = _layout == NewsLayout.Expanded;

            Panel.Layout = _layout;

            if (entryChanged && chat != null)
            {
                Photo.Source = ProfilePictureSource.Chat(clientService, chat);
                TitleLabel.Text = clientService.GetTitle(chat);
            }

            if (expanded)
            {
                if (chat != null)
                {
                    TitleLabel.Foreground = clientService.GetAccentBrush(chat, ActualTheme);
                }

                UpdateDateLabel();

                if (_captured && BriefText.Visibility == Visibility.Visible)
                {
                    Panel.BeginLeaving(BriefText);
                }
                else
                {
                    BriefText.Visibility = Visibility.Collapsed;
                }

                if (_captured && ThumbnailPanel.Visibility == Visibility.Visible)
                {
                    Panel.BeginLeaving(ThumbnailPanel);
                }
                else
                {
                    ThumbnailPanel.Visibility = Visibility.Collapsed;
                }

                UpdateManager.Unsubscribe(this, ref _thumbnailToken);

                UpdateExpanded(clientService);
            }
            else
            {
                TitleLabel.ClearValue(TextBlock.ForegroundProperty);
                UpdateDateLabel();

                RecycleExpanded(_captured);
                UpdateCompact(clientService);
            }
        }

        /// <summary>
        /// Refreshes the views beside the date, which only the expanded layout shows.
        /// </summary>
        public void UpdateInteractionInfo()
        {
            if (_templateApplied && _rendered != null && _renderedLayout == NewsLayout.Expanded)
            {
                UpdateDateLabel();
            }
        }

        private void UpdateDateLabel()
        {
            var message = _rendered.Message;
            var date = Formatter.ShortRelativeDate(message.Date);

            // The footer's views mark.
            if (_renderedLayout == NewsLayout.Expanded && message.InteractionInfo?.ViewCount > 0)
            {
                DateLabel.Text = "\uEA03\u00A0" + Formatter.ShortNumber(message.InteractionInfo.ViewCount) + "\u2003" + date;
            }
            else
            {
                DateLabel.Text = date;
            }
        }

        private void UpdateCompact(IClientService clientService)
        {
            var thumbnail = GetThumbnail(_entry.Oldest.Content, out Minithumbnail minithumbnail);
            if (thumbnail != null)
            {
                UpdateThumbnail(clientService, thumbnail, minithumbnail);
                ThumbnailPanel.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateManager.Unsubscribe(this, ref _thumbnailToken);
                _thumbnailController.Recycle();
                ThumbnailPanel.Visibility = Visibility.Collapsed;
            }

            // Without a thumbnail beside it, the text carries the media's emoji instead.
            BriefText.SetText(clientService, ChatCell.UpdateBriefLabel(_entry.Message.Content, false, thumbnail == null, out _));
            BriefText.SetQuery(Query ?? string.Empty);
            BriefText.Visibility = Visibility.Visible;
        }

        private void UpdateThumbnail(IClientService clientService, Thumbnail thumbnail, Minithumbnail minithumbnail)
        {
            _thumbnailWidth = thumbnail.Width;
            _thumbnailHeight = thumbnail.Height;

            var file = thumbnail.File;
            if (file.Local.IsDownloadingCompleted)
            {
                UpdateManager.Unsubscribe(this, ref _thumbnailToken);
                LoadThumbnail(file.Local.Path);
                return;
            }

            // Under the same hash as the full one, so it stays up until that one replaces it.
            if (minithumbnail != null)
            {
                _thumbnailController.Blur(minithumbnail.Data, 3, GetThumbnailHash());
            }
            else
            {
                _thumbnailController.Recycle();
            }

            UpdateManager.Subscribe(this, clientService, file, ref _thumbnailToken, UpdateThumbnailFile, true);

            if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                clientService.DownloadFile(file.Id, 1);
            }
        }

        private void UpdateThumbnailFile(File file)
        {
            if (_entry != null && _layout == NewsLayout.Compact && file.Local.IsDownloadingCompleted)
            {
                LoadThumbnail(file.Local.Path);
            }
        }

        // Decoded keeping its aspect, large enough to fill the square the brush crops it to.
        private void LoadThumbnail(string path)
        {
            var width = _thumbnailWidth;
            var height = _thumbnailHeight;

            if (width > 0 && height > 0)
            {
                var ratio = Math.Max(ThumbnailDecodeSize / width, ThumbnailDecodeSize / height);

                width = (int)(width * ratio);
                height = (int)(height * ratio);
            }

            _thumbnailController.Bitmap(path, width, height, GetThumbnailHash(), XamlRoot);
        }

        private int GetThumbnailHash()
        {
            var message = _entry.Oldest;
            return HashCode.Combine(message.ChatId, message.Id);
        }

        private void UpdateExpanded(IClientService clientService)
        {
            var message = _viewModel.GetMessage(_entry);
            if (message == _message)
            {
                return;
            }

            _message = message;

            EnsureExpanded();

            var text = message.Text;
            if (text != null && text != StyledText.Empty && text.Text.Length > 0 && message.Content is not MessageRichMessage)
            {
                Message.SetText(clientService, text);
                Message.SetQuery(Query);
                Message.Visibility = Visibility.Visible;
            }
            else
            {
                Message.Clear();
                Message.Visibility = Visibility.Collapsed;
            }

            UpdateMedia(message);
        }

        // The same reuse the bubble does: the control already held when it can take the content,
        // else one from the pool, else a new one.
        private void UpdateMedia(MessageViewModel message)
        {
            var content = message.GeneratedContent ?? message.Content;

            if (Media.Child is IContent media)
            {
                if (media.IsValid(content, true))
                {
                    media.UpdateMessage(message);
                    Media.Visibility = Visibility.Visible;
                    return;
                }

                ReleaseMedia(media);
            }

            if (_contentRecyclePool?.TryGet(content) is IContent recycled and UIElement element)
            {
                recycled.UpdateMessage(message);
                Media.Child = element;
            }
            else
            {
                Media.Child = MessageBubble.CreateContent(message, content, _contentRecyclePool);
            }

            Media.Visibility = Media.Child != null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ReleaseMedia(IContent media)
        {
            media.Recycle();

            // Pooled as its children, which any row can take, rather than whole.
            if (media is AlbumContent album)
            {
                album.ReleaseChildren();
                Media.Child = null;
            }
            else
            {
                // Detached before it is pooled: an album built next takes its children from the
                // pool, and would get this one while it is still Media's child.
                Media.Child = null;
                _contentRecyclePool?.Put(media);
            }
        }

        private void EnsureExpanded()
        {
            if (Message != null)
            {
                return;
            }

            Message = new MessageTextBlock();
            Media = new Border();

            Panel.Children.Add(Message);
            Panel.Children.Add(Media);

            Panel.Text = Message;
            Panel.Media = Media;

            if (IsLoaded)
            {
                Message.TextEntityClick += Message_TextEntityClick;
            }
        }

        // A switch being captured keeps the full text on screen to leave with the old layout.
        private void RecycleExpanded(bool switching)
        {
            _message = null;

            if (Message == null)
            {
                return;
            }

            if (switching && Message.Visibility == Visibility.Visible)
            {
                Panel.BeginLeaving(Message);
            }

            // BeginLeaving hides what has nowhere to leave from.
            if (Panel.LeavingText != Message)
            {
                Message.Clear();
                Message.Visibility = Visibility.Collapsed;
            }

            if (switching && Media.Visibility == Visibility.Visible)
            {
                Panel.BeginLeaving(Media);
            }

            if (Panel.LeavingMedia != Media)
            {
                ClearMedia();
                Media.Visibility = Visibility.Collapsed;
            }
        }

        private void ClearMedia()
        {
            if (Media.Child is IContent media)
            {
                ReleaseMedia(media);
            }

            Media.Child = null;
        }

        private void Message_TextEntityClick(object sender, TextEntityClickEventArgs e)
        {
            if (_message == null || _entry?.Delegate == null)
            {
                return;
            }

            if (e.Type is TextEntityTypeUrl or TextEntityTypeTextUrl)
            {
                var url = e.Type is TextEntityTypeTextUrl textUrl ? textUrl.Url : e.Text as string;
                var inApp = Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && MessageHelper.IsTelegramUrl(uri);

                _entry.Delegate.SendEvent(_message, new NewsfeedActionOpenLink(inApp));
            }

            MessageBubble.TextEntityClick(_message, e);
        }

        private static Thumbnail GetThumbnail(MessageContent content, out Minithumbnail minithumbnail)
        {
            minithumbnail = null;

            if (content is MessagePhoto { HasSpoiler: true } or MessageVideo { HasSpoiler: true } or MessageAnimation { HasSpoiler: true })
            {
                return null;
            }

            // Animation and sticker thumbnails can be MPEG4, GIF, TGS or WebM, which don't decode
            // into a bitmap.
            var thumbnail = content is MessagePhoto photo
                ? photo.Photo.GetThumbnail()
                : content.GetThumbnail();

            if (thumbnail?.Format is ThumbnailFormatJpeg)
            {
                minithumbnail = content.GetMinithumbnail();
                return thumbnail;
            }

            return null;
        }
    }
}
