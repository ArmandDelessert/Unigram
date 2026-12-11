//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Numerics;
using System.Threading.Tasks;
using Telegram.Controls.Media;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;

namespace Telegram.Views
{
    /// <summary>
    /// What the detail pane shows while no chat is open: the tips, or folded away, a line asking
    /// for a chat.
    /// </summary>
    public sealed partial class LandingPage : NavigationPage, IActivablePage
    {
        // The tips stay folded until their content has landed, so they never appear half built,
        // but not for longer than this when a request is slow.
        private static readonly TimeSpan RevealTimeout = TimeSpan.FromSeconds(2);

        private static readonly TimeSpan ShowDuration = TimeSpan.FromMilliseconds(400);
        private static readonly TimeSpan HideDuration = TimeSpan.FromMilliseconds(250);

        private INavigationService _navigationService;
        private IClientService _clientService;
        private IEventAggregator _aggregator;

        private bool _revealed;

        public LandingPage()
        {
            InitializeComponent();
            DataContext = new object();

            Retention = PageRetention.Keep;
            Transition = PageTransition.None;
        }

        public void Activate(INavigationService navigationService)
        {
            _navigationService = navigationService;
            _clientService ??= navigationService.Session.Resolve<IClientService>();
            _aggregator ??= navigationService.Session.Resolve<IEventAggregator>();
        }

        public void Deactivate(bool navigating)
        {
            Tips?.SetActive(false);
        }

        public void PopupOpened()
        {
        }

        public void PopupClosed()
        {
        }

        protected override void OnNavigatedTo(NavigatedEventArgs e)
        {
            if (_navigationService != null)
            {
                BlankPage.ResetChatTheme(_navigationService, ActualTheme, _clientService, _aggregator);
            }

            Tips?.Refresh();
            UpdateTips(false);
        }

        // The page is laid out only where it is seen: a single column covers it with the chat list,
        // and the tips are not realized, or asked for anything, until it is not covered.
        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (Tips == null)
            {
                UpdateTips(false);
            }
        }

        private void ToggleTips_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.AreLandingTipsCollapsed = !AppSettings.AreLandingTipsCollapsed;
            UpdateTips(true);
        }

        private void UpdateTips(bool animate)
        {
            var collapsed = AppSettings.AreLandingTipsCollapsed;
            ToggleTips.Glyph = collapsed ? Icons.LightbulbFilled : Icons.Dismiss;

            if (Tips == null)
            {
                if (collapsed || _navigationService == null || ActualWidth == 0)
                {
                    ShowHideSelectChat(true);
                    return;
                }

                FindName(nameof(Tips));

                Tips.Initialize(_navigationService);
                ShowHideTips(false, false);

                Reveal();
            }
            else if (_revealed)
            {
                ShowHideTips(!collapsed, animate);
            }
        }

        private async void Reveal()
        {
            var load = Tips.LoadAsync();
            await Task.WhenAny(load, Task.Delay(RevealTimeout));

            _revealed = true;
            ShowHideTips(!AppSettings.AreLandingTipsCollapsed, true);
        }

        private void ShowHideSelectChat(bool show)
        {
            ElementComposition.GetElementVisual(SelectChat).Opacity = show ? 1 : 0;
        }

        // The tips spring in from a tenth of their size and fade out flat, while the line under
        // them cross-fades the other way.
        private void ShowHideTips(bool show, bool animate)
        {
            var tips = ElementComposition.GetElementVisual(Tips);
            var selectChat = ElementComposition.GetElementVisual(SelectChat);

            var scale = show ? Vector3.One : new Vector3(0.1f, 0.1f, 1);

            Tips.IsHitTestVisible = show;
            Tips.SetActive(show);

            if (show)
            {
                Tips.Visibility = Visibility.Visible;
            }

            // The tips fill the page, so its centre is theirs, and it is laid out even while they
            // are collapsed.
            tips.CenterPoint = new Vector3(ActualSize / 2, 0);

            if (!animate)
            {
                tips.Opacity = show ? 1 : 0;
                tips.Scale = scale;
                selectChat.Opacity = show ? 0 : 1;
                return;
            }

            var compositor = tips.Compositor;
            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

            var duration = show ? ShowDuration : HideDuration;

            var scaleAnimation = compositor.CreateVector3KeyFrameAnimation();
            scaleAnimation.Duration = duration;

            if (show)
            {
                // Overshoots slightly before settling.
                scaleAnimation.InsertKeyFrame(1, scale, compositor.CreateCubicBezierEasingFunction(new Vector2(0.34f, 1.56f), new Vector2(0.64f, 1)));
            }
            else
            {
                scaleAnimation.InsertKeyFrame(1, scale);
            }

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(1, show ? 1 : 0);
            opacity.Duration = duration;

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(1, show ? 0 : 1);
            fade.Duration = duration;

            tips.StartAnimation("Scale", scaleAnimation);
            tips.StartAnimation("Opacity", opacity);
            selectChat.StartAnimation("Opacity", fade);

            batch.End();

            if (!show)
            {
                batch.Completed += HideBatch_Completed;
            }
        }

        // Collapsed once folded away, so that nothing on the cards takes focus or plays.
        private void HideBatch_Completed(object sender, CompositionBatchCompletedEventArgs args)
        {
            if (sender is CompositionScopedBatch batch)
            {
                batch.Completed -= HideBatch_Completed;
            }

            if (Tips != null && AppSettings.AreLandingTipsCollapsed)
            {
                Tips.Visibility = Visibility.Collapsed;
            }
        }
    }
}
