//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Numerics;
using Telegram.Common;
using Telegram.Controls.Media;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Td.Api;
using Telegram.Views.Popups;
using Windows.UI.Composition;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;

namespace Telegram.Controls
{
    public sealed partial class PlaybackHeader : UserControlEx
    {
        private IClientService _clientService;
        private INavigationService _navigationService;

        private readonly Visual _visual1;
        private readonly Visual _visual2;

        private Visual _visual;

        private long _chatId;
        private long _messageId;

        public PlaybackHeader()
        {
            InitializeComponent();

            Slider.AddHandler(KeyDownEvent, new KeyEventHandler(Slider_KeyDown), true);
            Slider.PositionChanged += Slider_PositionChanged;

            _visual1 = ElementComposition.GetElementVisual(Label1);
            _visual2 = ElementComposition.GetElementVisual(Label2);

            _visual = _visual1;
        }

        private bool _collapsed;

        protected override void OnLoaded()
        {
            // We unsubscribe first to avoid duplicated notifications
            LifetimeService.Current.Playback.SourceChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.StateChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.SettingsChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.PositionChanged -= OnPositionChanged;

            LifetimeService.Current.Playback.SourceChanged += OnPlaybackStateChanged;
            LifetimeService.Current.Playback.StateChanged += OnPlaybackStateChanged;
            LifetimeService.Current.Playback.SettingsChanged += OnPlaybackStateChanged;
            LifetimeService.Current.Playback.PositionChanged += OnPositionChanged;

            UpdateGlyph();
        }

        protected override void OnUnloaded()
        {
            LifetimeService.Current.Playback.SourceChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.StateChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.SettingsChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.PositionChanged -= OnPositionChanged;
        }

        public void Update(IClientService clientService, INavigationService navigationService)
        {
            _clientService = clientService;
            _navigationService = navigationService;

            // We unsubscribe first to avoid duplicated notifications
            LifetimeService.Current.Playback.SourceChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.StateChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.SettingsChanged -= OnPlaybackStateChanged;
            LifetimeService.Current.Playback.PositionChanged -= OnPositionChanged;

            if (IsConnected)
            {
                LifetimeService.Current.Playback.SourceChanged += OnPlaybackStateChanged;
                LifetimeService.Current.Playback.StateChanged += OnPlaybackStateChanged;
                LifetimeService.Current.Playback.SettingsChanged += OnPlaybackStateChanged;
                LifetimeService.Current.Playback.PositionChanged += OnPositionChanged;

                UpdateGlyph();
            }
        }

        private void OnPlaybackStateChanged(IPlaybackService sender, object args)
        {
            this.BeginOnUIThread(UpdateGlyph);
        }

        private void OnPositionChanged(IPlaybackService sender, PlaybackPositionChangedEventArgs args)
        {
            var position = args.Position;
            var duration = args.Duration;
            var playing = sender.IsAdvancing;
            var speed = sender.PlaybackSpeed;

            this.BeginOnUIThread(() => UpdatePosition(position, duration, playing, speed));
        }

        private void UpdatePosition(TimeSpan position, TimeSpan duration, bool playing, double speed)
        {
            if (Slider.IsScrubbing)
            {
                return;
            }

            Slider.UpdateValue(position, duration, playing, speed);
        }

        private void UpdatePosition()
        {
            var playback = LifetimeService.Current.Playback;
            UpdatePosition(playback.Position, playback.Duration, playback.IsAdvancing, playback.PlaybackSpeed);
        }

        private void UpdateGlyph()
        {
            UpdatePosition();

            var item = LifetimeService.Current.Playback.CurrentItem;
            if (item == null)
            {
                _chatId = 0;
                _messageId = 0;

                _collapsed = true;
                //Visibility = Visibility.Collapsed;

                return;
            }
            else
            {
                if (_collapsed)
                {
                    TitleLabel1.Text = TitleLabel2.Text = string.Empty;
                    SubtitleLabel1.Text = SubtitleLabel2.Text = string.Empty;
                }

                _collapsed = false;
            }

            VolumeButton.Glyph = LifetimeService.Current.Playback.Volume switch
            {
                double n when n > 0.66 => Icons.Speaker3,
                double n when n > 0.33 => Icons.Speaker2,
                double n when n > 0 => Icons.Speaker1,
                _ => Icons.SpeakerOff
            };

            PlaybackButton.IsPlaying = LifetimeService.Current.Playback.PlaybackState != PlaybackState.Paused;
            Automation.SetToolTip(PlaybackButton, LifetimeService.Current.Playback.PlaybackState == PlaybackState.Paused ? Strings.AccActionPlay : Strings.AccActionPause);

            if (item is PlaybackItemMessage message)
            {
                if (item.Performer.Length > 0)
                {
                    UpdateText(message.ChatId, message.Id, item.Title, "- " + item.Performer);
                }
                else
                {
                    UpdateText(message.ChatId, message.Id, item.Title, string.Empty);
                }

                var linkPreview = message.Message.Content is MessageText text ? text.LinkPreview : null;

                if (message.Message.Content is MessageVoiceNote || message.Message.Content is MessageVideoNote || linkPreview?.Type is LinkPreviewTypeVoiceNote or LinkPreviewTypeVideoNote)
                {
                    RepeatButton.Visibility = Visibility.Collapsed;
                    OrderButton.Visibility = Visibility.Collapsed;

                    UpdateSpeed(int.MaxValue);
                }
                else if (message.Message.Content is MessageAudio || linkPreview?.Type is LinkPreviewTypeAudio)
                {
                    RepeatButton.Visibility = Visibility.Visible;
                    OrderButton.Visibility = Visibility.Visible;

                    UpdateSpeed(item.Duration);
                    UpdateModes();
                }
            }
            else if (item is PlaybackItemProfileAudio audio)
            {
                if (item.Performer.Length > 0)
                {
                    UpdateText(audio.UserId, audio.Audio.AudioValue.Id, item.Title, "- " + item.Performer);
                }
                else
                {
                    UpdateText(audio.UserId, audio.Audio.AudioValue.Id, item.Title, string.Empty);
                }

                RepeatButton.Visibility = Visibility.Visible;
                OrderButton.Visibility = Visibility.Visible;

                UpdateSpeed(item.Duration);
                UpdateModes();
            }
        }

        private void UpdateText(long chatId, long messageId, string title, string subtitle)
        {
            if (_chatId == chatId && _messageId == messageId)
            {
                return;
            }

            var prev = _chatId == chatId && _messageId > messageId;

            _chatId = chatId;
            _messageId = messageId;

            var visualShow = _visual == _visual1 ? _visual2 : _visual1;
            var visualHide = _visual == _visual1 ? _visual1 : _visual2;

            var titleShow = _visual == _visual1 ? TitleLabel2 : TitleLabel1;
            var subtitleShow = _visual == _visual1 ? SubtitleLabel2 : SubtitleLabel1;

            var hide1 = _visual.Compositor.CreateVector3KeyFrameAnimation();
            hide1.InsertKeyFrame(0, new Vector3(0));
            hide1.InsertKeyFrame(1, new Vector3(prev ? -12 : 12, 0, 0));

            var hide2 = _visual.Compositor.CreateScalarKeyFrameAnimation();
            hide2.InsertKeyFrame(0, 1);
            hide2.InsertKeyFrame(1, 0);

            visualHide.StartAnimation("Offset", hide1);
            visualHide.StartAnimation("Opacity", hide2);

            titleShow.Text = title;
            subtitleShow.Text = subtitle;

            var show1 = _visual.Compositor.CreateVector3KeyFrameAnimation();
            show1.InsertKeyFrame(0, new Vector3(prev ? 12 : -12, 0, 0));
            show1.InsertKeyFrame(1, new Vector3(0));

            var show2 = _visual.Compositor.CreateScalarKeyFrameAnimation();
            show2.InsertKeyFrame(0, 0);
            show2.InsertKeyFrame(1, 1);

            visualShow.StartAnimation("Offset", show1);
            visualShow.StartAnimation("Opacity", show2);

            _visual = visualShow;
        }

        private void UpdateModes()
        {
            RepeatButton.IsChecked = LifetimeService.Current.Playback.IsRepeatEnabled;
            Automation.SetToolTip(RepeatButton, LifetimeService.Current.Playback.IsRepeatEnabled == null
                ? Strings.AccDescrRepeatOne
                : LifetimeService.Current.Playback.IsRepeatEnabled == true
                ? Strings.AccDescrRepeatList
                : Strings.AccDescrRepeatOff);

            var order = LifetimeService.Current.Playback.OrderMode;

            OrderButton.IsChecked = order == PlaybackOrderMode.Shuffle
                ? (bool?)null
                : order == PlaybackOrderMode.Reverse;
            Automation.SetToolTip(OrderButton, order == PlaybackOrderMode.Shuffle
                ? Strings.Shuffle
                : order == PlaybackOrderMode.Reverse
                ? Strings.ReverseOrder
                : Strings.NormalOrder);
        }

        private void UpdateSpeed(int duration)
        {
            SpeedText.Text = string.Format("{0:N1}x", LifetimeService.Current.Playback.PlaybackSpeed);
            SpeedButton.Badge = string.Format("{0:N1}x", LifetimeService.Current.Playback.PlaybackSpeed);

            SpeedText.Visibility = duration >= 10 * 60
                ? Visibility.Visible
                : Visibility.Collapsed;

            SpeedButton.Visibility = duration >= 10 * 60
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if (LifetimeService.Current.Playback.PlaybackState == PlaybackState.Paused)
            {
                LifetimeService.Current.Playback.Play();
            }
            else
            {
                LifetimeService.Current.Playback.Pause();
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            LifetimeService.Current.Playback.MoveNext();
        }

        private void Previous_Click(object sender, RoutedEventArgs e)
        {
            if (LifetimeService.Current.Playback.Position.TotalSeconds > 5)
            {
                LifetimeService.Current.Playback.Seek(TimeSpan.Zero);
            }
            else
            {
                LifetimeService.Current.Playback.MovePrevious();
            }
        }

        private void VolumeButton_Click(object sender, RoutedEventArgs e)
        {
            var slider = new MenuFlyoutSlider
            {
                Icon = MenuFlyoutHelper.CreateIcon(Icons.Speaker3),
                TextValueConverter = new TextValueProvider(newValue => string.Format("{0:P0}", newValue / 100)),
                IconValueConverter = new IconValueProvider(newValue => newValue switch
                {
                    double n when n > 66 => Icons.Speaker3,
                    double n when n > 33 => Icons.Speaker2,
                    double n when n > 0 => Icons.Speaker1,
                    _ => Icons.SpeakerOff
                }),
                FontWeight = FontWeights.SemiBold,
                Value = LifetimeService.Current.Playback.Volume * 100
            };

            slider.ValueChanged += VolumeSlider_ValueChanged;

            var flyout = new MenuFlyout();
            flyout.Items.Add(slider);
            flyout.ShowAt(VolumeButton, FlyoutPlacementMode.BottomEdgeAlignedRight);
        }

        private void VolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            LifetimeService.Current.Playback.Volume = e.NewValue / 100;

            VolumeButton.Glyph = LifetimeService.Current.Playback.Volume switch
            {
                double n when n > 0.66 => Icons.Speaker3,
                double n when n > 0.33 => Icons.Speaker2,
                double n when n > 0 => Icons.Speaker1,
                _ => Icons.SpeakerOff
            };
        }

        private void Repeat_Click(object sender, RoutedEventArgs e)
        {
            LifetimeService.Current.Playback.IsRepeatEnabled = RepeatButton.IsChecked;
            UpdateModes();
        }

        private void Order_Click(object sender, RoutedEventArgs e)
        {
            // The three-state toggle cycles itself, so the mode follows from where it landed.
            LifetimeService.Current.Playback.OrderMode = OrderButton.IsChecked == null
                ? PlaybackOrderMode.Shuffle
                : OrderButton.IsChecked == true
                ? PlaybackOrderMode.Reverse
                : PlaybackOrderMode.Normal;

            UpdateModes();
        }

        private void Speed_Click(object sender, RoutedEventArgs e)
        {
            var flyout = new MenuFlyout();
            flyout.CreatePlaybackSpeed(LifetimeService.Current.Playback.PlaybackSpeed, FlyoutPlacementMode.Bottom, UpdatePlaybackSpeed);
            flyout.ShowAt(SpeedButton, FlyoutPlacementMode.BottomEdgeAlignedRight);
        }

        private void UpdatePlaybackSpeed(double value)
        {
            LifetimeService.Current.Playback.PlaybackSpeed = value;
            SpeedText.Text = string.Format("{0:N1}x", value);
            SpeedButton.Badge = string.Format("{0:N1}x", value);

            // The bar is drawn as a line to the end of the track at the rate it was given, so
            // it has to be re-based now rather than at the next position update.
            UpdatePosition();
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            LifetimeService.Current.Playback?.Clear();
        }

        private void View_Click(object sender, RoutedEventArgs e)
        {
            var item = LifetimeService.Current.Playback.CurrentItem;
            if (item == null)
            {
                return;
            }

            if (item is PlaybackItemMessage message)
            {
                if (message.Message.Content is MessageAudio)
                {
                    _navigationService.ShowPopup(new PlaybackPopup(_navigationService));
                }
                else
                {
                    _navigationService.NavigateToChat(message.ChatId, message.Id);
                }
            }
            else if (item is PlaybackItemProfileAudio)
            {
                _navigationService.ShowPopup(new PlaybackPopup(_navigationService));
            }
        }



        private void Slider_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Right || e.Key == VirtualKey.Up)
            {
                LifetimeService.Current.Playback?.Seek(Slider.Position + TimeSpan.FromSeconds(5));
            }
            else if (e.Key == VirtualKey.Left || e.Key == VirtualKey.Down)
            {
                LifetimeService.Current.Playback?.Seek(Slider.Position - TimeSpan.FromSeconds(5));
            }
            else if (e.Key == VirtualKey.PageUp)
            {
                LifetimeService.Current.Playback?.Seek(Slider.Position + TimeSpan.FromSeconds(30));
            }
            else if (e.Key == VirtualKey.PageDown)
            {
                LifetimeService.Current.Playback?.Seek(Slider.Position - TimeSpan.FromSeconds(30));
            }
            else if (e.Key == VirtualKey.Home)
            {
                LifetimeService.Current.Playback?.Seek(TimeSpan.Zero);
            }
            else if (e.Key == VirtualKey.End)
            {
                LifetimeService.Current.Playback?.Seek(Slider.Duration);
            }
        }

        private void Slider_PositionChanged(object sender, PlaybackSliderPositionChanged e)
        {
            LifetimeService.Current.Playback?.Seek(e.NewPosition);
        }

        // Every size the player takes in the banner follows from these, the page insets and the
        // slide included.
        private const float DockedHeight = 40;

        // As tall as the cards under the chat header, and capped at their radius.
        private const float IslandHeight = 32;
        private const int IslandMaxRadius = 16;

        // From the pane's sides and top, as the chat's islands are.
        private const float IslandInset = 8;

        // How far the card reaches into the next island's inset, leaving the 4 between them that
        // the chat's islands keep.
        private const float IslandOverlap = 4;

        // The chat's islands under adaptive width.
        private const float IslandMaxWidth = 1024 - IslandInset * 2;

        private ThemeShadowEx _islandShadow;

        private int _islandRadius = -1;
        private bool _islandDocked;
        private bool _islandAdaptive;
        private bool _islandWallpaper;

        /// <summary>
        /// The height the player takes in the banner, and so how far it moves what is under it.
        /// </summary>
        public float BannerHeight => _islandDocked
            ? DockedHeight
            : IslandInset + IslandHeight - IslandOverlap;

        /// <summary>
        /// How far below its top it draws, which is further than <see cref="BannerHeight"/> as an
        /// island: the card reaches into what is under it, and over the wallpaper so does its shadow.
        /// </summary>
        public float BannerExtent => _islandDocked
            ? DockedHeight
            : IslandInset + IslandHeight + (_islandWallpaper ? (float)ThemeShadowEx.GetInsets(Constants.BubbleElevation).Bottom : 0);

        /// <summary>
        /// Shapes the player after the chat header's island, from the same settings: the radius of
        /// the composer, the docked layout and adaptive width. Docked, or at 0, it is the flat strip
        /// across the pane.
        /// </summary>
        /// <param name="wallpaper">
        /// Whether it is over the wallpaper, which sets it apart, so it takes the chat islands'
        /// shadow. Elsewhere it is over a background as light as it is, and it takes the settings
        /// cards' stroke instead.
        /// </param>
        public void UpdateIsland(bool wallpaper)
        {
            var radius = AppSettings.Appearance.CornerRadius;
            var adaptive = AppSettings.IsAdaptiveWideEnabled;
            var merged = radius == 0 || AppSettings.IsDockedLayoutEnabled;

            if (radius == _islandRadius && merged == _islandDocked && adaptive == _islandAdaptive && wallpaper == _islandWallpaper)
            {
                return;
            }

            _islandRadius = radius;
            _islandDocked = merged;
            _islandAdaptive = adaptive;
            _islandWallpaper = wallpaper;

            if (merged)
            {
                Island.Margin = new Thickness();
                Island.MaxWidth = double.PositiveInfinity;

                Card.ClearValue(Grid.CornerRadiusProperty);
                SliderClip.ClearValue(Border.CornerRadiusProperty);

                CardStroke.Visibility = Visibility.Collapsed;
                IslandShadow.Visibility = Visibility.Collapsed;

                if (_islandShadow != null)
                {
                    _islandShadow.IsVisible = false;
                }

                UpdateButtons(DockedHeight, null);
                return;
            }

            var card = Math.Min(radius, IslandMaxRadius);

            Island.Margin = new Thickness(IslandInset, IslandInset, IslandInset, -IslandOverlap);
            Island.MaxWidth = adaptive ? IslandMaxWidth : double.PositiveInfinity;

            Card.CornerRadius = SliderClip.CornerRadius = CardStroke.CornerRadius = new CornerRadius(card);

            CardStroke.Visibility = wallpaper ? Visibility.Collapsed : Visibility.Visible;

            if (wallpaper)
            {
                IslandShadow.RadiusX = IslandShadow.RadiusY = card;
                IslandShadow.Visibility = Visibility.Visible;

                _islandShadow ??= new ThemeShadowEx(IslandShadow, Constants.BubbleElevation);
                _islandShadow.IsVisible = true;
                _islandShadow.Invalidate();
            }
            else
            {
                IslandShadow.Visibility = Visibility.Collapsed;

                if (_islandShadow != null)
                {
                    _islandShadow.IsVisible = false;
                }
            }

            // Every button draws 4 in from the card's edges, the ends included, so all of them are
            // concentric with the card at 4 less.
            UpdateButtons(IslandHeight, new CornerRadius(Math.Max(4, card - 4)));

            ViewButton.CornerRadius = new CornerRadius(card);
        }

        private void UpdateButtons(double height, CornerRadius? radius)
        {
            PreviousButton.Height =
                PlaybackButton.Height =
                NextButton.Height =
                VolumeButton.Height =
                SpeedButton.Height =
                SpeedButton.MinHeight =
                RepeatButton.Height =
                OrderButton.Height =
                ClearButton.Height = height;

            if (radius is CornerRadius corners)
            {
                PreviousButton.CornerRadius =
                    PlaybackButton.CornerRadius =
                    NextButton.CornerRadius =
                    VolumeButton.CornerRadius =
                    SpeedButton.CornerRadius =
                    RepeatButton.CornerRadius =
                    OrderButton.CornerRadius =
                    ClearButton.CornerRadius = corners;
            }
            else
            {
                ViewButton.ClearValue(Control.CornerRadiusProperty);
                PreviousButton.ClearValue(Control.CornerRadiusProperty);
                PlaybackButton.ClearValue(Control.CornerRadiusProperty);
                NextButton.ClearValue(Control.CornerRadiusProperty);
                VolumeButton.ClearValue(Control.CornerRadiusProperty);
                SpeedButton.ClearValue(Control.CornerRadiusProperty);
                RepeatButton.ClearValue(Control.CornerRadiusProperty);
                OrderButton.ClearValue(Control.CornerRadiusProperty);
                ClearButton.ClearValue(Control.CornerRadiusProperty);
            }
        }

        private void Buttons_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ViewButton.Padding = new Thickness(LeftButtons.ActualWidth + 4, 0, RightButtons.ActualWidth + 4, 0);
        }
    }
}
