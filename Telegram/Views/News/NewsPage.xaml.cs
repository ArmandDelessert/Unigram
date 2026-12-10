//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Telegram.Common;
using Telegram.Controls.Cells;
using Telegram.Controls.Messages;
using Telegram.Controls.Media;
using Telegram.Navigation;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Services.Settings;
using Telegram.ViewModels.News;
using Windows.Foundation;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
#if CSWINRT3_0
using WindowsRuntime.InteropServices;
#endif

namespace Telegram.Views.News
{
    public sealed partial class NewsPage : HostedPage, IActivablePage
    {
        // How close to the top of Added the list gets before the next newer page is asked for.
        private const double NewerThreshold = 400;

        // A first page's rows rise and fade in one after another, as far as this many.
        private const int RevealRows = 12;

        private static readonly Random _random = new();

        public NewsViewModel ViewModel => DataContext as NewsViewModel;

        private ScrollViewer _scrollViewer;

        // Each tab's scroll position while the other one, or a search, is shown.
        private readonly string[] _positions = new string[2];

        // The list whose state the page shows, and whether that list is the search's.
        private NewsFeedCollection _items;
        private bool _showsSearch;

        // Which caught-up pair is shown, picked again each time a list reaches its end.
        private int _caughtUp;
        private bool _ended;

        // What the New posts button says, and whether it is meant to be on screen: it stays
        // visible while it scales and fades out.
        private string _newPostsText;
        private int _newPostsCount;
        private bool _newPostsShown;
        private CompositionScopedBatch _newPostsBatch;

        // Set from the first row of a list's first page until that page has rendered.
        private bool _wasEmpty = true;
        private bool _reveal;

        // Rows inserted at the top are anchored to the last visible row until the layout pass that
        // places them is done.
        private bool _anchoredToEnd;

        private readonly ThemeShadowEx _headerShadow;
        private readonly ThemeShadowEx _newPostsShadow;
        private readonly ThemeShadowEx _saveInterestsShadow;

        public NewsPage()
        {
            InitializeComponent();
            Transition = PageTransition.Entrance;
            Title = Strings.NewsTitle;

            _headerShadow = new ThemeShadowEx(HeaderShadow, Constants.BubbleElevation);
            _newPostsShadow = new ThemeShadowEx(NewPostsShadow, Constants.BubbleElevation);
            _saveInterestsShadow = new ThemeShadowEx(SaveInterestsShadow, Constants.BubbleElevation);

            // Kept while a post is open, so that coming back finds the feed where it was.
            Retention = PageRetention.Cache;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _scrollViewer = ScrollingHost.GetScrollViewer();

            if (_scrollViewer != null)
            {
                _scrollViewer.ViewChanged += OnViewChanged;
                _scrollViewer.DirectManipulationStarted += OnDirectManipulation;
                _scrollViewer.DirectManipulationCompleted += OnDirectManipulation;
            }

            ViewModel.Added.ReadPositionLoaded += OnReadPositionLoaded;
            ViewModel.InteractionInfoChanged += OnInteractionInfoChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ViewModel.ForYou.InsertingAtTop += OnInsertingAtTop;
            ViewModel.Added.InsertingAtTop += OnInsertingAtTop;
            ViewModel.InterestsChanged += OnInterestsChanged;
            ViewModel.AdsLoaded += OnAdsLoaded;

            // Handled or not: a click on a row or a link counts as much as one on the background.
            AddHandler(PointerPressedEvent, _pointerPressed ??= new PointerEventHandler(OnPointerPressed), true);
            AddHandler(PointerWheelChangedEvent, _pointerWheelChanged ??= new PointerEventHandler(OnPointerWheelChanged), true);
            AddHandler(KeyDownEvent, _keyDown ??= new KeyEventHandler(OnKeyDown), true);

            _window = ViewModel.NavigationService?.Window;

            if (_window != null)
            {
                _window.Activated += OnWindowActivated;
            }

            _covered = false;
            UpdateReading();

            UpdateIsland();
            UpdateLayoutButton();
            UpdateItems();
        }

        private PointerEventHandler _pointerPressed;

        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            ViewModel?.EndTimedOnInput();
            ViewModel?.Reads.OnInput();
        }

        // The settings only change on another page, so reading them as this one loads is enough.
        private int _islandRadius = -1;
        private bool _islandDocked;
        private bool _islandAdaptive;

        // The chat header's rules: the composer's radius, a gap of 8 around the island and 4 to
        // what is under it, the messages' column with adaptive width. Docked, or at 0, it is a flat
        // bar across the page with a line under it, no gaps and no shadow, and only its buttons
        // keep the radius.
        private void UpdateIsland()
        {
            var radius = AppSettings.Appearance.CornerRadius;
            var adaptive = AppSettings.IsAdaptiveWideEnabled;
            var merged = radius == 0 || AppSettings.IsDockedLayoutEnabled;

            if (radius == _islandRadius && merged == _islandDocked && adaptive == _islandAdaptive)
            {
                return;
            }

            _islandRadius = radius;
            _islandDocked = merged;
            _islandAdaptive = adaptive;

            var surface = merged ? 0 : radius;
            var margin = merged ? 0 : 8;
            var spacing = merged ? 0 : 4;

            // The search field is 32 tall, 8 in from the island's edge.
            var field = Math.Max(4, radius - 8);

            Header.Margin = new Thickness(margin, margin, margin, 0);
            Header.MaxWidth = adaptive && !merged ? 1024 - 2 * margin : double.PositiveInfinity;
            HeaderCard.CornerRadius = new CornerRadius(surface);
            HeaderCard.BorderThickness = merged ? new Thickness(0, 0, 0, 1) : new Thickness();
            HeaderShadow.RadiusX = HeaderShadow.RadiusY = surface;
            _headerShadow.IsVisible = !merged;
            _headerShadow.Invalidate();

            BackButton.CornerRadius = LayoutButton.CornerRadius = new CornerRadius(Math.Max(4, radius - 4));
            SearchField.CornerRadius = new CornerRadius(field);
            ReloadButton.CornerRadius = new CornerRadius(Math.Max(4, field - 2));

            // Floating whatever the layout, with their accent fill inset 4 from their edges. New
            // posts is 36 tall, and Save as tall as the header.
            var newPosts = Math.Min(radius, 18);

            NewPostsCard.CornerRadius = new CornerRadius(newPosts);
            NewPostsButton.CornerRadius = new CornerRadius(Math.Max(0, newPosts - 4));
            NewPostsShadow.RadiusX = NewPostsShadow.RadiusY = newPosts;
            _newPostsShadow.Invalidate();

            SaveInterestsCard.CornerRadius = new CornerRadius(radius);
            SaveInterestsButton.CornerRadius = new CornerRadius(Math.Max(0, radius - 4));
            SaveInterestsShadow.RadiusX = SaveInterestsShadow.RadiusY = radius;
            _saveInterestsShadow.Invalidate();

            ScrollingHost.Margin = new Thickness(0, spacing, 0, 0);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_scrollViewer != null)
            {
                _scrollViewer.ViewChanged -= OnViewChanged;
                _scrollViewer.DirectManipulationStarted -= OnDirectManipulation;
                _scrollViewer.DirectManipulationCompleted -= OnDirectManipulation;
                _scrollViewer = null;
            }

            if (ViewModel != null)
            {
                ViewModel.Added.ReadPositionLoaded -= OnReadPositionLoaded;
                ViewModel.InteractionInfoChanged -= OnInteractionInfoChanged;
                ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
                ViewModel.ForYou.InsertingAtTop -= OnInsertingAtTop;
                ViewModel.Added.InsertingAtTop -= OnInsertingAtTop;
                ViewModel.InterestsChanged -= OnInterestsChanged;
                ViewModel.AdsLoaded -= OnAdsLoaded;
            }

            if (_window != null)
            {
                _window.Activated -= OnWindowActivated;
                _window = null;
            }

            UpdateReading();

            if (_readPanel != null)
            {
                _readPanel.SizeChanged -= OnPanelSizeChanged;
                _readPanel = null;
            }

            ReleaseEndAnchor();

            if (_pointerPressed != null)
            {
                RemoveHandler(PointerPressedEvent, _pointerPressed);
                RemoveHandler(PointerWheelChangedEvent, _pointerWheelChanged);
                RemoveHandler(KeyDownEvent, _keyDown);
            }

            if (_items is INotifyPropertyChanged items)
            {
                items.PropertyChanged -= OnItemsPropertyChanged;
            }

            _items = null;
        }

        // The panel keeps the first visible row in place, which at the very top is row 0: rows
        // inserted above it would push what is on screen down. For the batch it keeps the last
        // visible row instead, and goes back once the batch is placed, as a page appended at the end
        // must not move the view either. The mode is read when the panel measures, so it is changed
        // only before the first mutation of a batch and after the pass that consumed it.
        private void OnInsertingAtTop(object sender, EventArgs e)
        {
            if (_anchoredToEnd || sender != _items || ScrollingHost.ItemsPanelRoot is not ItemsStackPanel panel)
            {
                return;
            }

            _anchoredToEnd = true;
            panel.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;

            ScrollingHost.LayoutUpdated += OnAnchorLayoutUpdated;
        }

        private void OnAnchorLayoutUpdated(object sender, object e)
        {
            ReleaseEndAnchor();
        }

        private void ReleaseEndAnchor()
        {
            if (!_anchoredToEnd)
            {
                return;
            }

            _anchoredToEnd = false;
            ScrollingHost.LayoutUpdated -= OnAnchorLayoutUpdated;

            if (ScrollingHost.ItemsPanelRoot is ItemsStackPanel panel)
            {
                panel.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(NewsViewModel.Items))
            {
                UpdateItems();
            }
        }

        private void OnItemsPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(NewsFeedCollection.State) or nameof(NewsFeedCollection.Count))
            {
                UpdateState();
                UpdateNewPosts();
                SchedulePlaceAds();
            }
        }

        // The binding has already put the new list in place: this follows it with the state, and
        // brings a tab back where it was left when a search ends.
        private void UpdateItems()
        {
            var items = ViewModel.Items;
            if (items != _items)
            {
                if (_items is INotifyPropertyChanged previous)
                {
                    previous.PropertyChanged -= OnItemsPropertyChanged;
                }

                if (items is INotifyPropertyChanged next)
                {
                    next.PropertyChanged += OnItemsPropertyChanged;
                }

                _items = items;

                ViewModel.Reads.EndAll();

                _ended = false;
                _wasEmpty = items.Count == 0;
            }

            var showsSearch = ViewModel.IsSearching;
            if (_showsSearch && !showsSearch)
            {
                RestorePosition(ViewModel.SelectedTab);
            }

            _showsSearch = showsSearch;

            UpdateState();
            UpdateNewPosts();
            UpdateSaveInterests();
            SchedulePlaceAds();
        }

        private void UpdateState()
        {
            var state = _items.State;

            // A list fills while still loading only with its first page.
            var empty = _items.Count == 0;
            if (_wasEmpty && !empty && state == NewsFeedState.Loading && !_reveal)
            {
                _reveal = true;
                VisualUtilities.QueueCallbackForCompositionRendered(EndReveal);
            }

            _wasEmpty = empty;

            var loading = state == NewsFeedState.Loading && _items.Count == 0;
            LoadingRing.IsActive = loading;
            LoadingRing.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;

            var ended = state is NewsFeedState.Ended or NewsFeedState.Empty;
            if (ended && !_ended)
            {
                _caughtUp = _random.Next(3);
            }

            _ended = ended;

            if (state is NewsFeedState.Empty or NewsFeedState.Failed)
            {
                EmptyState.Visibility = Visibility.Visible;
                CaughtUp.Visibility = Visibility.Collapsed;

                if (state == NewsFeedState.Failed)
                {
                    ShowEmpty(Strings.ErrorOccurred, null, false, true);
                }
                else if (_showsSearch)
                {
                    ShowEmpty(Strings.SearchEmptyViewTitle2, Strings.SearchEmptyViewFilteredSubtitle2, true, false);
                }
                else if (ViewModel.SelectedTab == NewsFeedTab.Added)
                {
                    ShowEmpty(Strings.NewsEmpty, Strings.NewsAddedEmpty, false, false);
                }
                else
                {
                    ShowEmpty(CaughtUpTitleText(), CaughtUpSubtitleText(), false, false);
                }
            }
            else
            {
                EmptyState.Visibility = Visibility.Collapsed;

                // Search results are one page, with nothing to be caught up on below them.
                if (state == NewsFeedState.Ended && !_showsSearch)
                {
                    CaughtUpTitle.Text = CaughtUpTitleText();
                    CaughtUpSubtitle.Text = CaughtUpSubtitleText();
                    CaughtUp.Visibility = Visibility.Visible;
                }
                else
                {
                    CaughtUp.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void ShowEmpty(string title, string subtitle, bool image, bool retry)
        {
            if (image)
            {
                FindName(nameof(EmptyImage));
            }

            if (EmptyImage != null)
            {
                EmptyImage.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
            }

            EmptyTitle.Text = title;
            EmptySubtitle.Text = subtitle ?? string.Empty;
            EmptySubtitle.Visibility = subtitle != null ? Visibility.Visible : Visibility.Collapsed;
            RetryButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        }

        private string CaughtUpTitleText()
        {
            return _caughtUp switch
            {
                1 => Strings.NewsCaughtUpTitleScroll,
                2 => Strings.NewsCaughtUpTitleHeadlines,
                _ => Strings.NewsCaughtUpTitle
            };
        }

        private string CaughtUpSubtitleText()
        {
            return _caughtUp switch
            {
                1 => Strings.NewsCaughtUpSubtitleScroll,
                2 => Strings.NewsCaughtUpSubtitleHeadlines,
                _ => Strings.NewsCaughtUpSubtitle
            };
        }

        private void OnViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (ViewModel.SelectedTab == NewsFeedTab.Added && !ViewModel.IsSearching)
            {
                if (ScrollingHost.ItemsPanelRoot is ItemsStackPanel panel && panel.FirstVisibleIndex >= 0 && panel.FirstVisibleIndex < ViewModel.Added.Count)
                {
                    ViewModel.SetTopEntry(ViewModel.Added[panel.FirstVisibleIndex]);
                }

                if (_scrollViewer.VerticalOffset < NewerThreshold)
                {
                    _ = ViewModel.Added.LoadNewerAsync();
                }
            }

            // After the read position, which it counts from.
            UpdateNewPosts();

            ViewAds();
            UpdateReads();

            if (!e.IsIntermediate)
            {
                SchedulePlaceAds();
            }
        }

        // Added: New posts while there are newer posts the list does not hold, otherwise how many
        // rows above the screen are newer than the read position. For you: New posts while rows a
        // refresh put on top are above the screen.
        private void UpdateNewPosts()
        {
            var count = 0;

            if (!ViewModel.IsSearching && ScrollingHost.ItemsPanelRoot is ItemsStackPanel panel)
            {
                var first = Math.Max(0, panel.FirstVisibleIndex);

                if (ViewModel.SelectedTab == NewsFeedTab.Added)
                {
                    count = ViewModel.Added.HasNewer && ViewModel.Added.Count > 0
                        ? -1
                        : ViewModel.CountUnseen(first);
                }
                else if (first == 0)
                {
                    ViewModel.ForYou.NewOnTop = 0;
                }
                else if (ViewModel.ForYou.NewOnTop > 0)
                {
                    count = -1;
                }
            }

            if (count != 0 && count != _newPostsCount)
            {
                _newPostsText = count < 0
                    ? Strings.NewsNewPosts
                    : string.Format(Strings.NewsNewPostsCount, count);

                NewPostsButton.Content = _newPostsText;
            }

            _newPostsCount = count;
            ShowHideNewPosts(count != 0);
        }

        private void ShowHideNewPosts(bool show)
        {
            if (_newPostsShown == show)
            {
                return;
            }

            _newPostsShown = show;
            NewPostsIsland.Visibility = Visibility.Visible;
            NewPostsIsland.IsHitTestVisible = show;

            var visual = ElementComposition.GetElementVisual(NewPostsIsland);
            var compositor = visual.Compositor;

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

            var scale = compositor.CreateVector3KeyFrameAnimation();
            scale.InsertKeyFrame(0, show ? new Vector3(0.5f, 0.5f, 1) : Vector3.One);
            scale.InsertKeyFrame(1, show ? Vector3.One : new Vector3(0.5f, 0.5f, 1));
            scale.Duration = Constants.FastAnimation;

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(0, show ? 0 : 1);
            opacity.InsertKeyFrame(1, show ? 1 : 0);
            opacity.Duration = Constants.FastAnimation;

            visual.StartAnimation("Scale", scale);
            visual.StartAnimation("Opacity", opacity);

            batch.End();
            batch.Completed += OnNewPostsAnimationCompleted;

            _newPostsBatch = batch;
        }

        private void OnNewPostsAnimationCompleted(object sender, CompositionBatchCompletedEventArgs args)
        {
            if (sender is CompositionScopedBatch batch)
            {
                batch.Completed -= OnNewPostsAnimationCompleted;
            }

            if (sender == _newPostsBatch)
            {
                _newPostsBatch = null;

                if (!_newPostsShown)
                {
                    NewPostsIsland.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void NewPostsIsland_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var visual = ElementComposition.GetElementVisual(NewPostsIsland);
            visual.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        }

        private void NewPosts_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel.SelectedTab == NewsFeedTab.Added && ViewModel.Added.HasNewer)
            {
                ViewModel.Added.ShowNewest();
            }
            else
            {
                ScrollToTop();
            }
        }

        private void ScrollToTop()
        {
            _scrollViewer?.ChangeView(null, 0, null);
        }

        private void OnReadPositionLoaded(object sender, NewsFeedEntry entry)
        {
            ViewModel.SetTopEntry(entry);

            if (ViewModel.Items == ViewModel.Added)
            {
                ScrollingHost.ScrollIntoView(entry, ScrollIntoViewAlignment.Leading);
            }

            // The read post opens at the top, with nothing above it to scroll up into yet.
            _ = ViewModel.Added.LoadNewerAsync();
        }

        private void OnInteractionInfoChanged(object sender, NewsFeedEntry entry)
        {
            if (ScrollingHost.ContainerFromItem(entry) is SelectorItem container && container.ContentTemplateRoot is NewsMessageCell cell)
            {
                cell.UpdateInteractionInfo();
            }
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.ItemContainer.ContentTemplateRoot is NewsInterestsCell interests)
            {
                if (!args.InRecycleQueue)
                {
                    UpdateInterests(args.ItemContainer, interests);

                    if (_reveal && args.ItemIndex < RevealRows)
                    {
                        Reveal(args.ItemContainer, args.ItemIndex);
                    }
                }

                args.Handled = true;
                return;
            }

            if (args.ItemContainer.ContentTemplateRoot is not NewsMessageCell cell)
            {
                return;
            }

            if (args.InRecycleQueue)
            {
                cell.AdLabelClick -= OnAdLabelClick;
                cell.Recycle();
                return;
            }

            if (args.Item is NewsFeedEntry entry)
            {
                // In case the container held the interests block, which may have been collapsed.
                if (args.ItemContainer.Visibility == Visibility.Collapsed)
                {
                    args.ItemContainer.Visibility = Visibility.Visible;
                }

                cell.AdLabelClick -= OnAdLabelClick;

                if (entry.IsSponsored)
                {
                    cell.AdLabelClick += OnAdLabelClick;
                }

                cell.UpdateEntry(ViewModel, entry, ViewModel.Layout);

                if (_reveal && args.ItemIndex < RevealRows)
                {
                    Reveal(args.ItemContainer, args.ItemIndex);
                }
            }

            args.Handled = true;
        }

        private void EndReveal()
        {
            _reveal = false;
        }

        private static void Reveal(UIElement container, int index)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(container, true);

            var visual = ElementComposition.GetElementVisual(container);
            var compositor = visual.Compositor;

            var delay = TimeSpan.FromMilliseconds(index * 30);

            var translation = compositor.CreateScalarKeyFrameAnimation();
            translation.InsertKeyFrame(0, 24);
            translation.InsertKeyFrame(1, 0);
            translation.Duration = Constants.SoftAnimation;
            translation.DelayTime = delay;
            translation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(0, 0);
            opacity.InsertKeyFrame(1, 1);
            opacity.Duration = Constants.SoftAnimation;
            opacity.DelayTime = delay;
            opacity.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

            visual.StartAnimation("Translation.Y", translation);
            visual.StartAnimation("Opacity", opacity);
        }

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is NewsFeedEntry { IsSponsored: true } ad)
            {
                ViewModel.OpenAd(ad, false);
            }
            else if (e.ClickedItem is NewsFeedEntry { IsInterests: false } entry)
            {
                // A cut post shows the rest of itself before it opens.
                if (ScrollingHost.ContainerFromItem(entry) is SelectorItem { ContentTemplateRoot: NewsMessageCell cell } && cell.ShowMore())
                {
                    return;
                }

                ViewModel.Open(entry);
            }
        }

        private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var container = (args.OriginalSource as DependencyObject)?.GetParentOrSelf<SelectorItem>();
            if (container == null || ScrollingHost.ItemFromContainer(container) is not NewsFeedEntry entry || entry.IsInterests)
            {
                return;
            }
            else if (entry.IsSponsored)
            {
                CreateAdMenu(entry).ShowAt(container, args);
                return;
            }

            var flyout = new MenuFlyout();

            // Only recommendations take feedback: Added is the user's own channels.
            if (entry.Recommendation != null)
            {
                flyout.CreateFlyoutItem(ViewModel.MarkInteresting, entry, Strings.NewsInteresting, Icons.ThumbLike);
                flyout.CreateFlyoutItem(ViewModel.MarkNotInterested, entry, Strings.NewsNotInterested, Icons.ThumbDislike);
                flyout.CreateFlyoutSeparator();
            }

            flyout.CreateFlyoutItem(ViewModel.Share, entry, Strings.ShareFile, Icons.Share);
            flyout.CreateFlyoutItem(ViewModel.CopyLink, entry, Strings.CopyLink, Icons.Link);

            flyout.ShowAt(container, args);
        }

        #region Sponsored

        private bool _placeAdsScheduled;

        // The list's posts and their containers, filled only while ads are placed.
        private readonly List<NewsFeedEntry> _posts = new();
        private readonly List<SelectorItem> _postContainers = new();

        private void OnAdsLoaded(object sender, EventArgs e)
        {
            SchedulePlaceAds();
        }

        // After the list has laid out what changed: it goes by the rows' places.
        private void SchedulePlaceAds()
        {
            if (_placeAdsScheduled)
            {
                return;
            }

            _placeAdsScheduled = true;
            this.PostOnUIThread(OnListUpdated, true);
        }

        private void OnListUpdated()
        {
            _placeAdsScheduled = false;

            PlaceAds();
            UpdateReads();
        }

        /// <summary>
        /// Puts the list's waiting ads among its posts, as many as fit. The first goes after
        /// <see cref="NewsSponsoredQueue.FirstAfter"/> posts, each next one at least
        /// <see cref="NewsSponsoredQueue.Between"/> posts and two screens after the one before it,
        /// and only where it cannot be seen arriving: after a post that goes on below the screen, or
        /// one not laid out yet. A feed that ends before the first ad has it at its end. Out of ads,
        /// more are asked for once the last one is reached.
        /// </summary>
        private void PlaceAds()
        {
            var viewModel = ViewModel;
            if (viewModel == null || viewModel.IsSearching || _scrollViewer == null)
            {
                return;
            }

            var items = viewModel.Items;
            var queue = viewModel.GetAds(items);
            var screen = _scrollViewer.ViewportHeight;

            if (queue == null || items.Count == 0 || items.State == NewsFeedState.Failed || screen <= 0 || ScrollingHost.ItemsPanelRoot is not ItemsStackPanel panel)
            {
                return;
            }

            if (queue.Pending.Count > 0 || queue.CanLoad)
            {
                PlaceAds(items, queue, panel, screen);
            }

            ViewAds();
        }

        private void PlaceAds(NewsFeedCollection items, NewsSponsoredQueue queue, ItemsStackPanel panel, double screen)
        {
            var ended = items.State == NewsFeedState.Ended;
            var lastLaidOut = -1;
            var known = 0d;
            var knownCount = 0;

            for (int i = 0; i < items.Count; i++)
            {
                var entry = items[i];
                if (entry.IsInterests || entry.IsSponsored)
                {
                    continue;
                }

                SelectorItem container = null;

                // Only these have a container: asking for the others' is a call each.
                if (i >= panel.FirstCacheIndex && i <= panel.LastCacheIndex)
                {
                    container = ScrollingHost.ContainerFromIndex(i) as SelectorItem;

                    if (container != null && container.ActualSize.Y > 0)
                    {
                        entry.Height = container.ActualSize.Y;
                        lastLaidOut = _posts.Count;
                    }
                    else
                    {
                        container = null;
                    }
                }

                if (entry.Height > 0)
                {
                    known += entry.Height;
                    knownCount++;
                }

                _posts.Add(entry);
                _postContainers.Add(container);
            }

            // A post never laid out counts as long as an average one.
            var estimate = knownCount > 0 ? known / knownCount : screen / 4;

            while (queue.Pending.Count > 0)
            {
                var last = queue.LastPlaced;
                var lastIndex = IndexOfPost(last);

                // Its post left the feed: there is nothing to count from.
                if (last != null && lastIndex < 0)
                {
                    break;
                }

                var from = lastIndex + (last == null ? queue.FirstAfter : queue.Between);

                // After the first ad, an ad stands between posts, never at the feed's end.
                var end = last != null && ended ? _posts.Count - 1 : _posts.Count;

                var anchor = -1;
                var gap = 0d;

                for (int k = lastIndex + 1; k < end; k++)
                {
                    var container = _postContainers[k];
                    var below = container == null && k > lastLaidOut;

                    // The distance after an ad is measured, so it waits for its posts' layout.
                    if (below && last != null)
                    {
                        break;
                    }

                    gap += _posts[k].Height > 0 ? _posts[k].Height : estimate;

                    if (k < from || (last != null && gap < 2 * screen))
                    {
                        continue;
                    }

                    // Not where it would be seen arriving, nor behind the user.
                    if (container != null ? GetBottom(container) < screen : !below)
                    {
                        continue;
                    }

                    anchor = k;
                    break;
                }

                if (anchor < 0 && last == null && ended)
                {
                    anchor = Math.Min(from, _posts.Count - 1);
                }

                if (anchor < 0)
                {
                    break;
                }

                var ad = queue.Pending[0];
                queue.Pending.RemoveAt(0);

                ad.After = _posts[anchor];
                queue.Placed.Add(ad);

                items.Insert(items.IndexOf(ad.After) + 1, ad);
            }

            if (queue.CanLoad)
            {
                var last = queue.LastPlaced;
                if (last == null || (IndexOfPost(last) <= lastLaidOut && !ended))
                {
                    queue.Load();
                }
            }

            _posts.Clear();
            _postContainers.Clear();
        }

        // The post an ad stands after, whose row is replaced when the post is edited.
        private int IndexOfPost(NewsFeedEntry ad)
        {
            if (ad == null)
            {
                return -1;
            }

            var after = ad.After;

            for (int i = 0; i < _posts.Count; i++)
            {
                if (_posts[i] == after || _posts[i].Contains(after.Newest.ChatId, after.Newest.Id))
                {
                    ad.After = _posts[i];
                    return i;
                }
            }

            return -1;
        }

        private double GetBottom(UIElement container)
        {
            var point = container.TransformToVisual(_scrollViewer).TransformPoint(new Point(0, container.ActualSize.Y));
            return point.Y;
        }

        // An ad at least half on screen, not counting what shows under the header, is viewed, once.
        private void ViewAds()
        {
            var queue = ViewModel.IsSearching ? null : ViewModel.GetAds(ViewModel.Items);
            if (queue == null)
            {
                return;
            }

            foreach (var entry in queue.Placed)
            {
                if (entry.IsViewed || ScrollingHost.ContainerFromItem(entry) is not SelectorItem container)
                {
                    continue;
                }

                var height = container.ActualSize.Y;
                if (height <= 0)
                {
                    continue;
                }

                var end = GetBottom(container);
                var visible = Math.Min(_scrollViewer.ViewportHeight, end) - Math.Max(0, end - height);

                if (visible * 2 >= height)
                {
                    ViewModel.ViewAd(entry);
                }
            }
        }

        private void OnAdLabelClick(object sender, NewsFeedEntry entry)
        {
            CreateAdMenu(entry).ShowAt(sender as FrameworkElement);
        }

        private MenuFlyout CreateAdMenu(NewsFeedEntry entry)
        {
            var sponsored = entry.Sponsored;
            var flyout = new MenuFlyout();

            var info = new MenuFlyoutSubItem
            {
                Text = Strings.SponsoredMessageSponsorReportable,
                Icon = MenuFlyoutHelper.CreateIcon(Icons.Megaphone)
            };

            if (!string.IsNullOrEmpty(sponsored.Sponsor.Url))
            {
                info.CreateFlyoutItem(ViewModel.OpenAd, entry, GetDisplayUrl(sponsored.Sponsor.Url), Icons.Link);
            }

            if (!string.IsNullOrEmpty(sponsored.Sponsor.Info))
            {
                info.CreateFlyoutItem(ViewModel.CopyAdInfo, sponsored.Sponsor.Info, sponsored.Sponsor.Info, Icons.Megaphone);
            }

            if (!string.IsNullOrEmpty(sponsored.AdditionalInfo))
            {
                info.CreateFlyoutItem(ViewModel.CopyAdInfo, sponsored.AdditionalInfo, sponsored.AdditionalInfo, Icons.Info);
            }

            if (info.Items.Count > 0)
            {
                flyout.Items.Add(info);
                flyout.CreateFlyoutSeparator();
            }

            flyout.CreateFlyoutItem(ViewModel.CopyAd, entry, Strings.Copy, Icons.Copy);
            flyout.CreateFlyoutItem(ViewModel.ShowAboutAds, Strings.AboutRevenueSharingAds, Icons.Info);

            if (sponsored.CanBeReported)
            {
                flyout.CreateFlyoutItem(ViewModel.ReportAd, entry, Strings.ReportAd, Icons.HandRight);
            }

            return flyout;
        }

        // The whole link, without its scheme.
        private static string GetDisplayUrl(string url)
        {
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return url.Substring(8);
            }
            else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return url.Substring(7);
            }

            return url;
        }

        #endregion

        #region Reads

        private WindowContext _window;
        private ItemsStackPanel _readPanel;

        private PointerEventHandler _pointerWheelChanged;
        private KeyEventHandler _keyDown;

        // By a popup, the viewer or anything else over the whole window.
        private bool _covered;

        public void Activate(INavigationService navigationService)
        {
        }

        public void Deactivate(bool navigating)
        {
        }

        public void PopupOpened()
        {
            _covered = true;
            UpdateReading();
        }

        public void PopupClosed()
        {
            _covered = false;
            UpdateReading();
        }

        private void OnWindowActivated(object sender, WindowActivatedEventArgs e)
        {
            UpdateReading();
        }

        private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
        {
            ViewModel?.Reads.OnInput();
        }

        private void OnKeyDown(object sender, KeyRoutedEventArgs e)
        {
            ViewModel?.Reads.OnInput();
        }

        // Neither a pan of the touchpad nor one that goes on after its press raises pointer events.
        private void OnDirectManipulation(object sender, object e)
        {
            ViewModel?.Reads.OnInput();
        }

        private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateReads();
        }

        // The posts are read while News is loaded and not covered, in the active window.
        private void UpdateReading()
        {
            if (ViewModel == null)
            {
                return;
            }

            ViewModel.Reads.SetActive(_window != null && _window.IsActive && !_covered);
            UpdateReads();
        }

        /// <summary>
        /// Tells what is on screen: as the list scrolls, and as its rows come, go or change height,
        /// all of which resize its panel.
        /// </summary>
        private void UpdateReads()
        {
            if (ViewModel is not NewsViewModel { Reads: { IsActive: true } reads } || _scrollViewer == null || ScrollingHost.ItemsPanelRoot is not ItemsStackPanel panel)
            {
                return;
            }

            if (_readPanel != panel)
            {
                if (_readPanel != null)
                {
                    _readPanel.SizeChanged -= OnPanelSizeChanged;
                }

                _readPanel = panel;
                _readPanel.SizeChanged += OnPanelSizeChanged;
            }

            var items = ViewModel.Items;
            var offset = _scrollViewer.VerticalOffset;
            var viewport = _scrollViewer.ViewportHeight;

            reads.BeginUpdate();

            if (panel.FirstVisibleIndex >= 0)
            {
                var last = Math.Min(panel.LastVisibleIndex, items.Count - 1);

                for (int i = panel.FirstVisibleIndex; i <= last; i++)
                {
                    var entry = items[i];
                    if (entry.IsInterests || entry.IsSponsored)
                    {
                        continue;
                    }

                    if (ScrollingHost.ContainerFromIndex(i) is not SelectorItem container || container.ContentTemplateRoot is not NewsMessageCell cell)
                    {
                        continue;
                    }

                    var height = container.ActualSize.Y;
                    var start = container.ActualOffset.Y - offset;
                    var top = Math.Max(0, -start);
                    var bottom = Math.Min(height, viewport - start);

                    if (bottom > top)
                    {
                        reads.Show(entry, cell.IsWhole, top, bottom, height, viewport);
                    }
                }
            }

            reads.EndUpdate();
        }

        #endregion

        #region Interests

        // Under the list's last row, and the Save button's height and gap over it while it shows.
        private const double ListSpacing = 16;
        private const double SaveInterestsHeight = 48 + 16;

        private double ListBottom => ListSpacing + (_saveInterestsShown ? SaveInterestsHeight : 0);

        private bool _saveInterestsShown;
        private CompositionScopedBatch _saveInterestsBatch;

        private void OnInterestsChanged(object sender, EventArgs e)
        {
            var entry = ViewModel.ForYou.Interests;
            if (entry != null && ScrollingHost.ContainerFromItem(entry) is SelectorItem { ContentTemplateRoot: NewsInterestsCell cell } container)
            {
                UpdateInterests(container, cell);
            }

            UpdateSaveInterests();
        }

        // The block takes no room until there is something in it: the categories, or Retry.
        private void UpdateInterests(SelectorItem container, NewsInterestsCell cell)
        {
            var viewModel = ViewModel;

            container.Visibility = viewModel.InterestCategories.Count > 0 || viewModel.HasInterestsFailed
                ? Visibility.Visible
                : Visibility.Collapsed;

            cell.UpdateInterests(viewModel);
        }

        private void UpdateSaveInterests()
        {
            var viewModel = ViewModel;
            if (viewModel == null)
            {
                return;
            }

            var saving = viewModel.IsSavingInterests;

            SaveInterestsCount.Text = viewModel.SelectedInterestCount.ToString();
            SaveInterestsContent.Opacity = saving ? 0 : 1;
            SaveInterestsRing.IsActive = saving;
            SaveInterestsRing.Visibility = saving ? Visibility.Visible : Visibility.Collapsed;

            AutomationProperties.SetName(SaveInterestsButton, string.Format("{0}, {1}", Strings.NewsSaveInterests, viewModel.SelectedInterestCount));

            ShowHideSaveInterests(viewModel.CanSaveInterests);
        }

        private void ShowHideSaveInterests(bool show)
        {
            if (_saveInterestsShown == show)
            {
                return;
            }

            _saveInterestsShown = show;
            SaveInterestsIsland.Visibility = Visibility.Visible;
            SaveInterestsIsland.IsHitTestVisible = show;

            var padding = ScrollingHost.Padding;
            ScrollingHost.Padding = new Thickness(padding.Left, padding.Top, padding.Right, ListBottom);

            var visual = ElementComposition.GetElementVisual(SaveInterestsIsland);
            var compositor = visual.Compositor;

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

            var scale = compositor.CreateVector3KeyFrameAnimation();
            scale.InsertKeyFrame(0, show ? new Vector3(0.5f, 0.5f, 1) : Vector3.One);
            scale.InsertKeyFrame(1, show ? Vector3.One : new Vector3(0.5f, 0.5f, 1));
            scale.Duration = Constants.FastAnimation;

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(0, show ? 0 : 1);
            opacity.InsertKeyFrame(1, show ? 1 : 0);
            opacity.Duration = Constants.FastAnimation;

            visual.StartAnimation("Scale", scale);
            visual.StartAnimation("Opacity", opacity);

            batch.End();
            batch.Completed += OnSaveInterestsAnimationCompleted;

            _saveInterestsBatch = batch;
        }

        private void OnSaveInterestsAnimationCompleted(object sender, CompositionBatchCompletedEventArgs args)
        {
            if (sender is CompositionScopedBatch batch)
            {
                batch.Completed -= OnSaveInterestsAnimationCompleted;
            }

            if (sender == _saveInterestsBatch)
            {
                _saveInterestsBatch = null;

                if (!_saveInterestsShown)
                {
                    SaveInterestsIsland.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void SaveInterestsIsland_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var visual = ElementComposition.GetElementVisual(SaveInterestsIsland);
            visual.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        }

        private void SaveInterests_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.SaveInterests();
        }

        #endregion

        // Raised before the selection moves, so a click on the open tab still finds it selected.
        private void Navigation_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (ViewModel != null && Navigation.Items.IndexOf(e.ClickedItem) == (int)ViewModel.SelectedTab)
            {
                ScrollToTop();
            }
        }

        private void Navigation_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ViewModel == null || Navigation.SelectedIndex < 0)
            {
                return;
            }

            var tab = (NewsFeedTab)Navigation.SelectedIndex;
            if (tab == ViewModel.SelectedTab)
            {
                return;
            }

            // A search shows the same results from either tab: each tab keeps the position it had
            // when the search began.
            if (ViewModel.IsSearching)
            {
                ViewModel.SelectedTab = tab;
                return;
            }

            SavePosition(ViewModel.SelectedTab);

            // Swaps ItemsSource through the binding before returning.
            ViewModel.SelectedTab = tab;

            RestorePosition(tab);
        }

        private void SearchField_TextChanged(object sender, TextChangedEventArgs e)
        {
            // The tab is still the list shown until the search is sent.
            if (!ViewModel.IsSearching && ViewModel.Query.Length == 0)
            {
                SavePosition(ViewModel.SelectedTab);
            }

            ViewModel.Query = SearchField.Text;
        }

        private void SavePosition(NewsFeedTab tab)
        {
            _positions[(int)tab] = ListViewPersistenceHelper.GetRelativeScrollPosition(ScrollingHost, ItemToKey);
        }

        private void RestorePosition(NewsFeedTab tab)
        {
            var position = _positions[(int)tab];
            if (position != null)
            {
                _ = ListViewPersistenceHelper.SetRelativeScrollPositionAsync(ScrollingHost, position, KeyToItem);
            }
        }

        private string ItemToKey(object item)
        {
            var index = ViewModel.Items.IndexOf(item as NewsFeedEntry);
            return index != -1 ? index.ToString() : string.Empty;
        }

        private IAsyncOperation<object> KeyToItem(string key)
        {
            return AsyncInfo.Run(token =>
            {
                object item = null;
                if (int.TryParse(key, out var index) && index < ViewModel.Items.Count)
                {
                    item = ViewModel.Items[index];
                }

                return Task.FromResult(item);
            });
        }

        private void Reload_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.Reload();
        }

        private void Layout_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ResetHeights();
            SwitchLayout(ViewModel.Layout == NewsLayout.Compact ? NewsLayout.Expanded : NewsLayout.Compact);
            UpdateLayoutButton();
        }

        // Shows the layout a click switches to.
        private void UpdateLayoutButton()
        {
            var label = ViewModel.Layout == NewsLayout.Compact
                ? Strings.NewsExpanded
                : Strings.NewsCompact;

            LayoutButton.Glyph = ViewModel.Layout == NewsLayout.Compact
                ? Icons.ArrowMaximize
                : Icons.ArrowMinimize;

            AutomationProperties.SetName(LayoutButton, label);
            ToolTipService.SetToolTip(LayoutButton, label);
        }

        // Every realized row is captured where it is, the new layout is applied and arranged at once,
        // and each row then moves from its old place to its new one. The top row keeps its place on
        // screen, so it is the one the rest move around.
        private void SwitchLayout(NewsLayout layout)
        {
            if (ScrollingHost.ItemsPanelRoot is not ItemsStackPanel panel || _scrollViewer == null)
            {
                ViewModel.Layout = layout;
                UpdateRealizedCells();
                return;
            }

            var offset = _scrollViewer.VerticalOffset;
            var center = _scrollViewer.ViewportHeight / 2;

            // The row under the middle of the viewport stays where it is: it is the one being
            // read, where the first visible row is often mostly scrolled away.
            SelectorItem anchor = null;

            foreach (var child in panel.Children)
            {
                if (child is SelectorItem container && container.ContentTemplateRoot is NewsMessageCell cell)
                {
                    var top = container.ActualOffset.Y - offset;
                    cell.CaptureLayout(top);

                    if (top <= center && top + container.ActualSize.Y > center)
                    {
                        anchor = container;
                    }
                }
            }

            if (anchor == null && panel.FirstVisibleIndex >= 0)
            {
                anchor = ScrollingHost.ContainerFromIndex(panel.FirstVisibleIndex) as SelectorItem;
            }

            var anchorTop = anchor != null
                ? anchor.ActualOffset.Y - offset
                : 0;

            ViewModel.Layout = layout;
            UpdateRealizedCells();

            ScrollingHost.UpdateLayout();

            offset = _scrollViewer.VerticalOffset;

            if (anchor != null)
            {
                var shift = anchor.ActualOffset.Y - offset - anchorTop;
                if (Math.Abs(shift) >= 0.5)
                {
                    // The rows are placed against the offset asked for: the scroll viewer can report
                    // it only once the change has gone through.
                    offset = Math.Max(0, Math.Min(offset + shift, _scrollViewer.ScrollableHeight));

                    _scrollViewer.ChangeView(null, offset, null, true);
                    ScrollingHost.UpdateLayout();
                }
            }

            foreach (var child in panel.Children)
            {
                if (child is SelectorItem container && container.ContentTemplateRoot is NewsMessageCell cell)
                {
                    cell.AnimateLayout(container, container.ActualOffset.Y - offset);
                }
            }
        }

        // Containers realized later take the layout in ContainerContentChanging.
        private void UpdateRealizedCells()
        {
            if (ScrollingHost.ItemsPanelRoot == null)
            {
                return;
            }

            foreach (var child in ScrollingHost.ItemsPanelRoot.Children)
            {
                if (child is SelectorItem container && container.ContentTemplateRoot is NewsMessageCell cell && ScrollingHost.ItemFromContainer(container) is NewsFeedEntry entry)
                {
                    cell.UpdateEntry(ViewModel, entry, ViewModel.Layout);
                }
            }
        }
    }
}
