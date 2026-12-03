//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Telegram.Controls.Media;
using Telegram.Native.Controls;
using Telegram.Navigation;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.ViewModels.Folders;
using Telegram.Views;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls.Cells
{
    public sealed partial class ChatShareCell : ControlEx, IMultipleElement
    {
        private readonly CellSelection _selection = new();

        public ChatShareCell()
        {
            DefaultStyleKey = typeof(ChatShareCell);
        }

        #region InitializeComponent

        private Grid PhotoPanel;
        private ProfilePicture Photo;
        private CustomEmojiIcon BotVerified;
        private TextBlock TitleLabel;
        private IdentityIcon Identity;

        // Deferred
        private Border OnlineBadge;

        private bool _templateApplied;

        protected override void OnApplyTemplate()
        {
            PhotoPanel = GetTemplateChild(nameof(PhotoPanel)) as Grid;
            Photo = GetTemplateChild(nameof(Photo)) as ProfilePicture;
            BotVerified = GetTemplateChild(nameof(BotVerified)) as CustomEmojiIcon;
            TitleLabel = GetTemplateChild(nameof(TitleLabel)) as TextBlock;
            Identity = GetTemplateChild(nameof(Identity)) as IdentityIcon;

            _selection.SetTarget(PhotoPanel, Photo, 36, 18, 17);

            _templateApplied = true;

            if (_useProperties)
            {
                Photo.Source = _photoSource;
                _selection.SetCornerRadius(Photo.ComputedShape == ProfilePictureShape.Superellipse ? 9 : 18);
                TitleLabel.Text = _title ?? string.Empty;

                _photoSource = null;
                _title = null;
            }
        }

        #endregion

        private bool _useProperties;

        public string Glyph
        {
            set
            {
                PhotoSource = ProfilePictureSourceText.GetGlyph(value, long.MinValue);
            }
        }

        private ProfilePictureSource _photoSource;
        public ProfilePictureSource PhotoSource
        {
            set
            {
                if (_templateApplied)
                {
                    Photo.Source = value;
                    _selection.SetCornerRadius(Photo.ComputedShape == ProfilePictureShape.Superellipse ? 9 : 18);
                }
                else
                {
                    _photoSource = value;
                    _useProperties = true;
                }
            }
        }

        private string _title;
        public string Title
        {
            get => TitleLabel?.Text;
            set
            {
                if (_templateApplied)
                {
                    TitleLabel.Text = value;
                }
                else
                {
                    _title = value;
                    _useProperties = true;
                }
            }
        }

        protected override void OnLoaded()
        {
            _selection.Register();
        }

        protected override void OnUnloaded()
        {
            _selection.Unregister();
        }

        public void UpdateChat(IClientService clientService, ContainerContentChangingEventArgs args, ContainerContentChangingHandler callback)
        {
            var chat = args.Item as Chat;
            if (chat == null)
            {
                return;
            }

            args.ItemContainer.Tag = args.Item;
            Tag = args.Item;

            if (args.Phase == 0)
            {
                if (chat.Type is ChatTypeSecret)
                {
                    TitleLabel.Foreground = BootStrapper.Current.Resources["TelegramSecretChatForegroundBrush"] as Brush;
                    TitleLabel.Text = Icons.LockClosedFilled14 + "\u00A0" + clientService.GetTitle(chat);
                }
                else
                {
                    TitleLabel.ClearValue(TextBlock.ForegroundProperty);
                    TitleLabel.Text = clientService.GetTitle(chat);
                }
            }
            else if (args.Phase == 2)
            {
                Photo.Source = ProfilePictureSource.Chat(clientService, chat);
                Identity.SetStatus(clientService, chat, BotVerified);

                _selection.SetCornerRadius(Photo.ComputedShape == ProfilePictureShape.Superellipse ? 9 : 18);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(callback);
            }

            args.Handled = true;
        }

        public void UpdateUser(IClientService clientService, ContainerContentChangingEventArgs args, ContainerContentChangingHandler callback)
        {
            var user = args.Item as User;
            if (user == null)
            {
                return;
            }

            args.ItemContainer.Tag = args.Item;
            Tag = args.Item;

            if (args.Phase == 0)
            {
                TitleLabel.Text = user.FullName();
            }
            else if (args.Phase == 2)
            {
                Photo.Source = ProfilePictureSource.User(clientService, user);
                Identity.SetStatus(clientService, user, BotVerified);

                _selection.SetCornerRadius(18);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(callback);
            }

            args.Handled = true;
        }


        public void UpdateMessageSender(IClientService clientService, ContainerContentChangingEventArgs args, ContainerContentChangingHandler callback)
        {
            var messageSender = args.Item as MessageSender;
            if (messageSender == null)
            {
                return;
            }

            args.ItemContainer.Tag = args.Item;
            Tag = args.Item;

            if (args.Phase == 0)
            {
                if (clientService.TryGetUser(messageSender, out User user))
                {
                    TitleLabel.Text = user.FullName();
                }
                else if (clientService.TryGetChat(messageSender, out Chat chat))
                {
                    TitleLabel.Text = clientService.GetTitle(chat);
                }
            }
            else if (args.Phase == 2)
            {
                if (clientService.TryGetUser(messageSender, out User user))
                {
                    Photo.Source = ProfilePictureSource.User(clientService, user);
                    Identity.SetStatus(clientService, user, BotVerified);
                }
                else if (clientService.TryGetChat(messageSender, out Chat chat))
                {
                    Photo.Source = ProfilePictureSource.Chat(clientService, chat);
                    Identity.SetStatus(clientService, chat, BotVerified);
                }

                _selection.SetCornerRadius(Photo.ComputedShape == ProfilePictureShape.Superellipse ? 9 : 18);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(callback);
            }

            args.Handled = true;
        }

        public void UpdateSharedChat(IClientService clientService, ContainerContentChangingEventArgs args, ContainerContentChangingHandler callback)
        {
            var chat = args.Item as Chat;
            if (chat == null)
            {
                return;
            }

            args.ItemContainer.Tag = args.Item;
            Tag = args.Item;

            if (args.Phase == 0)
            {
                if (chat.Type is ChatTypeSecret)
                {
                    TitleLabel.Foreground = BootStrapper.Current.Resources["TelegramSecretChatForegroundBrush"] as Brush;
                    TitleLabel.Text = Icons.LockClosedFilled14 + "\u00A0" + clientService.GetTitle(chat);
                }
                else
                {
                    TitleLabel.ClearValue(TextBlock.ForegroundProperty);
                    TitleLabel.Text = clientService.GetTitle(chat);
                }
            }
            else if (args.Phase == 2)
            {
                Photo.Source = ProfilePictureSource.Chat(clientService, chat);
                Identity.SetStatus(clientService, chat, BotVerified);

                _selection.SetCornerRadius(Photo.ComputedShape == ProfilePictureShape.Superellipse ? 9 : 18);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(callback);
            }

            args.Handled = true;
        }

        public void UpdateChatFolder(FolderFlag folder)
        {
            Photo.Source = ProfilePictureSourceText.GetGlyph(MainPage.GetFolderIcon(folder.Flag), (int)folder.Flag);
            Identity.ClearStatus(BotVerified);

            Stroke = ProfilePictureSourceText.GetBrush((int)folder.Flag);

            _selection.SetCornerRadius(18);

            switch (folder.Flag)
            {
                case ChatListFolderFlags.IncludeContacts:
                    TitleLabel.Text = Strings.FilterContacts;
                    break;
                case ChatListFolderFlags.IncludeNonContacts:
                    TitleLabel.Text = Strings.FilterNonContacts;
                    break;
                case ChatListFolderFlags.IncludeGroups:
                    TitleLabel.Text = Strings.FilterGroups;
                    break;
                case ChatListFolderFlags.IncludeChannels:
                    TitleLabel.Text = Strings.FilterChannels;
                    break;
                case ChatListFolderFlags.IncludeBots:
                    TitleLabel.Text = Strings.FilterBots;
                    break;

                case ChatListFolderFlags.ExcludeMuted:
                    TitleLabel.Text = Strings.FilterMuted;
                    break;
                case ChatListFolderFlags.ExcludeRead:
                    TitleLabel.Text = Strings.FilterRead;
                    break;
                case ChatListFolderFlags.ExcludeArchived:
                    TitleLabel.Text = Strings.FilterArchived;
                    break;

                case ChatListFolderFlags.ExistingChats:
                    TitleLabel.Text = Strings.FilterExistingChats;
                    break;
                case ChatListFolderFlags.NewChats:
                    TitleLabel.Text = Strings.FilterNewChats;
                    break;
            }
        }

        #region Stroke

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register("Stroke", typeof(Brush), typeof(ChatShareCell), new PropertyMetadata(null, OnStrokeChanged));

        private static void OnStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ChatShareCell)d)._selection.SetStroke(e.NewValue as Brush);
        }

        #endregion

        #region SelectionStroke

        public SolidColorBrush SelectionStroke
        {
            get => (SolidColorBrush)GetValue(SelectionStrokeProperty);
            set => SetValue(SelectionStrokeProperty, value);
        }

        public static readonly DependencyProperty SelectionStrokeProperty =
            DependencyProperty.Register("SelectionStroke", typeof(SolidColorBrush), typeof(ChatShareCell), new PropertyMetadata(null, OnSelectionStrokeChanged));

        private static void OnSelectionStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ChatShareCell)d)._selection.SetSelectionStroke(e.NewValue as SolidColorBrush);
        }

        #endregion

        public void UpdateState(bool selected, bool animate, bool multiple)
        {
            _selection.UpdateState(selected, animate);
        }
    }
}
