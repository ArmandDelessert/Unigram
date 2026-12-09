//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using System;
using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Telegram.Common;
using Telegram.Controls.Cells;
using Telegram.Controls.Messages;
using Telegram.Controls.Media;
using Telegram.Navigation;
using Telegram.Services.Settings;
using Telegram.ViewModels.News;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
#if CSWINRT3_0
using WindowsRuntime.InteropServices;
#endif

namespace Telegram.Views.News
{
    public sealed partial class NewsPage : HostedPage
    {
        // How close to the top of Added the list gets before the next newer page is asked for.
        private const double NewerThreshold = 400;

        private static readonly Random _random = new();

        public NewsViewModel ViewModel => DataContext as NewsViewModel;

        private ScrollViewer _scrollViewer;

        private readonly MessageContentRecyclePool _contentRecyclePool = new();

        // Each tab's scroll position while the other one, or a search, is shown.
        private readonly string[] _positions = new string[2];

        // The list whose state the page shows, and whether that list is the search's.
        private NewsFeedCollection _items;
        private bool _showsSearch;

        // Which caught-up pair is shown, picked again each time a list reaches its end.
        private int _caughtUp;
        private bool _ended;

        public NewsPage()
        {
            InitializeComponent();
            Transition = PageTransition.Entrance;
            Title = Strings.NewsTitle;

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
            }

            ViewModel.Added.ReadPositionLoaded += OnReadPositionLoaded;
            ViewModel.InteractionInfoChanged += OnInteractionInfoChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;

            UpdateLayoutButton();
            UpdateItems();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_scrollViewer != null)
            {
                _scrollViewer.ViewChanged -= OnViewChanged;
                _scrollViewer = null;
            }

            if (ViewModel != null)
            {
                ViewModel.Added.ReadPositionLoaded -= OnReadPositionLoaded;
                ViewModel.InteractionInfoChanged -= OnInteractionInfoChanged;
                ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            if (_items is INotifyPropertyChanged items)
            {
                items.PropertyChanged -= OnItemsPropertyChanged;
            }

            _items = null;

            _contentRecyclePool.Clear();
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

                _ended = false;
            }

            var showsSearch = ViewModel.IsSearching;
            if (_showsSearch && !showsSearch)
            {
                RestorePosition(ViewModel.SelectedTab);
            }

            _showsSearch = showsSearch;

            UpdateState();
        }

        private void UpdateState()
        {
            var state = _items.State;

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
            if (ViewModel.SelectedTab != NewsFeedTab.Added || ViewModel.IsSearching)
            {
                return;
            }

            if (ScrollingHost.ItemsPanelRoot is ItemsStackPanel panel && panel.FirstVisibleIndex >= 0 && panel.FirstVisibleIndex < ViewModel.Added.Count)
            {
                ViewModel.SetTopEntry(ViewModel.Added[panel.FirstVisibleIndex]);
            }

            if (_scrollViewer.VerticalOffset < NewerThreshold)
            {
                _ = ViewModel.Added.LoadNewerAsync();
            }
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
            if (args.ItemContainer.ContentTemplateRoot is not NewsMessageCell cell)
            {
                return;
            }

            if (args.InRecycleQueue)
            {
                cell.Recycle();
                return;
            }

            if (args.Item is NewsFeedEntry entry)
            {
                cell.UpdateEntry(ViewModel, _contentRecyclePool, entry, ViewModel.Layout);
            }

            args.Handled = true;
        }

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is NewsFeedEntry entry)
            {
                ViewModel.Open(entry);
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

            var anchor = panel.FirstVisibleIndex >= 0
                ? ScrollingHost.ContainerFromIndex(panel.FirstVisibleIndex) as SelectorItem
                : null;

            var anchorTop = anchor != null
                ? anchor.ActualOffset.Y - offset
                : 0;

            foreach (var child in panel.Children)
            {
                if (child is SelectorItem container && container.ContentTemplateRoot is NewsMessageCell cell)
                {
                    cell.CaptureLayout(container.ActualOffset.Y - offset);
                }
            }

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
                    cell.UpdateEntry(ViewModel, _contentRecyclePool, entry, ViewModel.Layout);
                }
            }
        }
    }
}
