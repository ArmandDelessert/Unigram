//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Microsoft.Graphics.Canvas.Geometry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Telegram.Collections;
using Telegram.Common;
using Telegram.Controls;
using Telegram.Controls.Cells;
using Telegram.Controls.Media;
using Telegram.Navigation.Services;
using Telegram.Services;
using Telegram.Services.Wallet;
using Telegram.Streams;
using Telegram.Td;
using Telegram.Td.Api;
using Telegram.Views.Grams;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;

namespace Telegram.Views.Stars.Popups
{
    public interface IResoldGiftsPopup
    {
        void UpdateAttributes();

        /// <summary>
        /// A page arrived. <paramref name="updateFilters"/> marks the first page of a request
        /// without attributes, the only one that carries the counts of every value.
        /// </summary>
        void UpdateItems(ResoldGiftsCollection sender, GiftsForResale gifts, bool updateFilters);

        ResourceDictionary Resources { get; }
    }

    public partial class ResoldGiftFilter
    {
        public ResoldGiftFilter(UpgradedGiftModelCount model)
        {
            Name = model.Model.Name;
            TotalCount = model.TotalCount;
            Id = model.Model.Sticker.Id;
            Sticker = model.Model.Sticker;
            Attribute = new UpgradedGiftAttributeIdModel(model.Model.Sticker.Id);
        }

        public ResoldGiftFilter(UpgradedGiftBackdropCount backdrop)
        {
            Name = backdrop.Backdrop.Name;
            TotalCount = backdrop.TotalCount;
            Id = backdrop.Backdrop.Id;
            Colors = backdrop.Backdrop.Colors;
            Attribute = new UpgradedGiftAttributeIdBackdrop(backdrop.Backdrop.Id);
        }

        public ResoldGiftFilter(UpgradedGiftSymbolCount symbol)
        {
            Name = symbol.Symbol.Name;
            TotalCount = symbol.TotalCount;
            Id = symbol.Symbol.Sticker.Id;
            Sticker = symbol.Symbol.Sticker;
            Attribute = new UpgradedGiftAttributeIdSymbol(symbol.Symbol.Sticker.Id);
        }

        public string Name { get; }

        public int TotalCount { get; }

        public long Id { get; }

        public Sticker Sticker { get; }

        public UpgradedGiftBackdropColors Colors { get; }

        public UpgradedGiftAttributeId Attribute { get; }
    }

    public partial class ResoldGiftFilterManager
    {
        private readonly UpgradedGiftAttributeId _attributeType;

        private readonly Dictionary<long, ResoldGiftFilter> _map;

        private readonly List<ResoldGiftFilter> _items;

        private readonly HashSet<long> _selected = new();

        private readonly IClientService _clientService;
        private readonly IResoldGiftsPopup _popup;
        private readonly Microsoft.UI.Xaml.Controls.DropDownButton _sender;

        private MenuFlyout _flyout;
        private IList<long> _prev;
        private string _query;

        // Several values are often picked at once, so a toggle leaves the menu open.
        private bool _keepOpen;

        private const long SelectAllId = -1;
        private const long EmptyId = -2;

        public ResoldGiftFilterManager(IClientService clientService, IResoldGiftsPopup popup, Microsoft.UI.Xaml.Controls.DropDownButton sender, IEnumerable<UpgradedGiftModelCount> models)
            : this(clientService, popup, sender, models.Select(x => new ResoldGiftFilter(x)))
        {
            _attributeType = new UpgradedGiftAttributeIdModel(-1);
        }

        public ResoldGiftFilterManager(IClientService clientService, IResoldGiftsPopup popup, Microsoft.UI.Xaml.Controls.DropDownButton sender, IEnumerable<UpgradedGiftBackdropCount> backdrops)
            : this(clientService, popup, sender, backdrops.Select(x => new ResoldGiftFilter(x)))
        {
            _attributeType = new UpgradedGiftAttributeIdBackdrop(-1);
        }

        public ResoldGiftFilterManager(IClientService clientService, IResoldGiftsPopup popup, Microsoft.UI.Xaml.Controls.DropDownButton sender, IEnumerable<UpgradedGiftSymbolCount> symbols)
            : this(clientService, popup, sender, symbols.Select(x => new ResoldGiftFilter(x)))
        {
            _attributeType = new UpgradedGiftAttributeIdSymbol(-1);
        }

        public ResoldGiftFilterManager(IClientService clientService, IResoldGiftsPopup popup, Microsoft.UI.Xaml.Controls.DropDownButton sender, IEnumerable<ResoldGiftFilter> items)
        {
            _clientService = clientService;
            _popup = popup;
            _sender = sender;

            // The values listed most first. OrderByDescending is stable, so ties keep the server's order.
            _items = items.OrderByDescending(x => x.TotalCount).ToList();

            _map = _items.ToDictionary(x => x.Id);
            _selected = _map.Keys.ToHashSet();
        }

        public bool HasFilter => _selected.Count < _items.Count;

        /// <summary>
        /// Back to every value, without reloading the list.
        /// </summary>
        public void Reset()
        {
            foreach (var item in _items)
            {
                _selected.Add(item.Id);
            }

            UpdateContent();
        }

        public void ShowAt()
        {
            // TODO: MenuFlyout isn't a great choice because it's not virtualized
            // Replace by using a Flyout with a normal ListView inside, as it happens for interactions

            var flyout = new MenuFlyout();
            flyout.MenuFlyoutPresenterStyle = _popup.Resources["ResaleMenuFlyoutPresenterStyle"] as Style;

            MenuFlyoutItemBase hook = PopulateFlyout(flyout, null, false);

            void handler(object sender, RoutedEventArgs e)
            {
                hook.Loaded -= handler;

                var presenter = hook.GetParent<MenuFlyoutPresenter>();
                var search = presenter?.GetChild<TextBox>();

                if (_items.Count > 8)
                {
                    search.TextChanged += Search_TextChanged;
                }
                else
                {
                    search.Visibility = Visibility.Collapsed;
                }
            }

            if (hook != null)
            {
                hook.Loaded += handler;
            }

            _flyout = flyout;
            _query = null;

            flyout.Closing += Flyout_Closing;
            flyout.Closed += Flyout_Closed;
            flyout.ShowAt(_sender, FlyoutPlacementMode.Bottom);
        }

        public IEnumerable<UpgradedGiftAttributeId> GetAttributes()
        {
            if (_selected.Count < _items.Count)
            {
                foreach (var id in _selected)
                {
                    if (_map.TryGetValue(id, out var item))
                    {
                        yield return item.Attribute;
                    }
                }
            }
        }

        private MenuFlyoutItemBase PopulateFlyout(MenuFlyout flyout, string query, bool update)
        {
            MenuFlyoutItemBase hook = null;

            var next = new List<long>();

            if (_selected.Count < _items.Count)
            {
                next.Add(SelectAllId);
            }

            var found = false;

            foreach (var item in _items)
            {
                if (query != null && !ClientEx.SearchByPrefix(item.Name, query))
                {
                    continue;
                }

                next.Add(item.Id);
                found = true;
            }

            if (!found)
            {
                next.Add(EmptyId);
            }

            var prev = (update ? _prev : null) ?? Array.Empty<long>();
            var diff = DiffCalculator.Create(prev, next);

            while (diff.Next())
            {
                if (diff.State == DiffState.Add)
                {
                    if (diff.NewValue == EmptyId)
                    {
                        var empty = new MenuFlyoutItem();
                        empty.Text = EmptyString();
                        empty.IsEnabled = false;

                        hook ??= empty;
                        flyout.Items.Insert(diff.NewIndex, empty);
                    }
                    else if (diff.NewValue == SelectAllId)
                    {
                        var toggle = new ToggleMenuFlyoutItem();
                        toggle.Text = Strings.SelectAll;
                        toggle.Icon = MenuFlyoutHelper.CreateIcon(Icons.CheckmarkCircle);
                        toggle.Command = new RelayCommand(SelectAll);

                        hook ??= toggle;
                        flyout.Items.Insert(diff.NewIndex, toggle);

                    }
                    else if (_map.TryGetValue(diff.NewValue, out ResoldGiftFilter filter))
                    {
                        var toggle = new ToggleMenuFlyoutItem();
                        toggle.Text = string.Format("{0} **{1}**", filter.Name, filter.TotalCount);
                        toggle.IsChecked = _selected.Contains(filter.Id);
                        toggle.CommandParameter = filter.Id;
                        toggle.Command = new RelayCommand<long>(SelectItem);
                        toggle.Style = _popup.Resources["StickerToggleMenuFlyoutItemStyle"] as Style;
                        toggle.Icon = MenuFlyoutHelper.CreateIcon(Icons.CheckmarkCircle);

                        if (filter.Sticker != null)
                        {
                            toggle.Tag = new CustomEmojiIcon
                            {
                                Source = DelayedFileSource.FromSticker(_clientService, filter.Sticker)
                            };
                        }
                        else if (filter.Colors != null)
                        {
                            toggle.Tag = new Border
                            {
                                Background = new SolidColorBrush(filter.Colors.CenterColor.ToColor()),
                                Width = 20,
                                Height = 20,
                                CornerRadius = new CornerRadius(10)
                            };
                        }

                        hook ??= toggle;
                        flyout.Items.Insert(diff.NewIndex, toggle);
                    }
                }
                else if (diff.State == DiffState.Move && diff.OldIndex < flyout.Items.Count && diff.NewIndex < flyout.Items.Count)
                {
                    var item = flyout.Items[diff.OldIndex];
                    flyout.Items.RemoveAt(diff.OldIndex);
                    flyout.Items.Insert(diff.NewIndex, item);
                }
                else if (diff.State == DiffState.Remove && diff.OldIndex < flyout.Items.Count)
                {
                    flyout.Items.RemoveAt(diff.OldIndex);
                }
            }

            _prev = next;
            return hook;
        }

        private void Flyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
        {
            // A menu item runs its command before it closes the menu, so the flag is set by now.
            if (_keepOpen)
            {
                _keepOpen = false;
                args.Cancel = true;
            }
        }

        private void Flyout_Closed(object sender, object e)
        {
            if (sender is MenuFlyout flyout)
            {
                flyout.Closing -= Flyout_Closing;
                flyout.Closed -= Flyout_Closed;
            }

            _flyout = null;
            _keepOpen = false;
        }

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is not TextBox search)
            {
                return;
            }

            _query = string.IsNullOrWhiteSpace(search.Text)
                ? null
                : search.Text;

            PopulateFlyout(_flyout, _query, true);
        }

        private void SelectItem(long id)
        {
            if (_selected.Count == _items.Count)
            {
                _selected.Clear();
                _selected.Add(id);
            }

            else if (_selected.Contains(id))
            {
                if (_selected.Count == 1)
                {
                    SelectAll();
                    return;
                }

                _selected.Remove(id);
            }
            else
            {
                _selected.Add(id);
            }

            _popup.UpdateAttributes();
            UpdateContent();
            UpdateFlyout();
        }

        private void SelectAll()
        {
            foreach (var model in _items)
            {
                _selected.Add(model.Id);
            }

            _popup.UpdateAttributes();
            UpdateContent();
            UpdateFlyout();
        }

        private void UpdateContent()
        {
            _sender.Content = _selected.Count < _items.Count
                ? Locale.Declension(PluralStringKey(), _selected.Count)
                : DefaultString();
        }

        private void UpdateFlyout()
        {
            if (_flyout == null)
            {
                return;
            }

            _keepOpen = true;

            PopulateFlyout(_flyout, _query, true);

            // A toggle flips itself when clicked, and picking one value out of all of them unticks the rest.
            foreach (var item in _flyout.Items)
            {
                if (item is ToggleMenuFlyoutItem toggle)
                {
                    toggle.IsChecked = toggle.CommandParameter is long id && _selected.Contains(id);
                }
            }
        }

        private string EmptyString()
        {
            return _attributeType switch
            {
                UpgradedGiftAttributeIdModel => Strings.Gift2ResaleFiltersModelEmpty,
                UpgradedGiftAttributeIdBackdrop => Strings.Gift2ResaleFiltersBackdropEmpty,
                UpgradedGiftAttributeIdSymbol => Strings.Gift2ResaleFiltersSymbolEmpty,
                _ => null
            };
        }

        private string PluralStringKey()
        {
            return _attributeType switch
            {
                UpgradedGiftAttributeIdModel => Strings.R.Gift2ResaleFilterModels,
                UpgradedGiftAttributeIdBackdrop => Strings.R.Gift2ResaleFilterBackdrops,
                UpgradedGiftAttributeIdSymbol => Strings.R.Gift2ResaleFilterSymbols,
                _ => null
            };
        }

        private string DefaultString()
        {
            return _attributeType switch
            {
                UpgradedGiftAttributeIdModel => Strings.Gift2ResaleFilterModel,
                UpgradedGiftAttributeIdBackdrop => Strings.Gift2ResaleFilterBackdrop,
                UpgradedGiftAttributeIdSymbol => Strings.Gift2ResaleFilterSymbol,
                _ => null
            };
        }
    }

    public enum GiftResaleCurrency
    {
        Stars,
        Grams,
        Fragment
    }

    /// <summary>
    /// Which listings the market shows: those for Stars, for Grams, and those sold on Fragment.
    /// The server decides which of the three can be offered and which start ticked.
    /// </summary>
    public sealed partial class GiftResaleCurrencies
    {
        private bool _forStars;
        private bool _forGrams;
        private bool _forFragment;

        private readonly bool _defaultStars;
        private readonly bool _defaultGrams;
        private readonly bool _defaultFragment;

        private GiftResaleCurrencies()
        {
            IsCrafting = true;
        }

        public GiftResaleCurrencies(IClientService clientService, MessageSender receiverId)
        {
            var options = clientService.Options;

            IsStarsAvailable = options.ShowGiftResaleStarFilter;

            // Without the wallet the Grams listings, mostly sold on-chain, could not be paid for.
            IsGramsAvailable = options.ShowGiftResaleGramFilter && options.CanUseTonWallet;

            // A Fragment listing is paid from the wallet and can only be bought for oneself.
            IsFragmentAvailable = options.CanBuyOnChainGifts && options.CanUseTonWallet && (receiverId == null || receiverId.IsUser(options.MyId));

            _defaultStars = IsStarsAvailable && options.SelectGiftResaleStarFilterByDefault;
            _defaultGrams = IsGramsAvailable && options.SelectGiftResaleGramFilterByDefault;
            _defaultFragment = IsFragmentAvailable;

            if (!_defaultStars && !_defaultGrams && !_defaultFragment)
            {
                _defaultStars = IsStarsAvailable;
                _defaultGrams = IsGramsAvailable;
            }

            Reset();
        }

        /// <summary>
        /// Back to what the market opens with.
        /// </summary>
        public void Reset()
        {
            _forStars = _defaultStars;
            _forGrams = _defaultGrams;
            _forFragment = _defaultFragment;
        }

        /// <summary>
        /// Every option shown, those that start unticked too.
        /// </summary>
        public void PickAll()
        {
            _forStars = IsStarsAvailable;
            _forGrams = IsGramsAvailable;
            _forFragment = IsFragmentAvailable;
        }

        public bool HasChanges => _forStars != _defaultStars || _forGrams != _defaultGrams || _forFragment != _defaultFragment;

        /// <summary>
        /// An option is shown but starts unticked, so the filters are its only way in.
        /// </summary>
        public bool HasSourceOffByDefault => IsStarsAvailable && !_defaultStars || IsGramsAvailable && !_defaultGrams;

        /// <summary>
        /// Nothing to ask for when every option is hidden: a request without any would return the
        /// Stars and Grams listings, the very ones that are hidden.
        /// </summary>
        public bool HasSource => IsCrafting || _forStars || _forGrams || _forFragment;

        public int AvailableCount => (IsStarsAvailable ? 1 : 0) + (IsGramsAvailable ? 1 : 0) + (IsFragmentAvailable ? 1 : 0);

        /// <summary>
        /// Listings that can be crafted with, whatever they are sold for.
        /// </summary>
        public static GiftResaleCurrencies ForCrafting()
        {
            return new GiftResaleCurrencies();
        }

        public bool IsCrafting { get; }

        public bool IsStarsAvailable { get; }

        public bool IsGramsAvailable { get; }

        public bool IsFragmentAvailable { get; }

        public bool ForStars => _forStars;

        public bool ForGrams => _forGrams;

        public bool ForFragment => _forFragment;

        public bool IsStarsOnly => _forStars && !_forGrams && !_forFragment;

        public bool CanShowStarsOnly => IsStarsAvailable && (IsGramsAvailable || IsFragmentAvailable);

        public bool IsAvailable(GiftResaleCurrency currency)
        {
            return currency switch
            {
                GiftResaleCurrency.Stars => IsStarsAvailable,
                GiftResaleCurrency.Grams => IsGramsAvailable,
                _ => IsFragmentAvailable
            };
        }

        public bool IsSelected(GiftResaleCurrency currency)
        {
            return currency switch
            {
                GiftResaleCurrency.Stars => _forStars,
                GiftResaleCurrency.Grams => _forGrams,
                _ => _forFragment
            };
        }

        /// <summary>
        /// False when nothing changed: the last ticked option stays ticked, as no listing is for
        /// none of them.
        /// </summary>
        public bool Toggle(GiftResaleCurrency currency)
        {
            var selected = IsSelected(currency);
            if (selected && (_forStars ? 1 : 0) + (_forGrams ? 1 : 0) + (_forFragment ? 1 : 0) == 1)
            {
                return false;
            }

            switch (currency)
            {
                case GiftResaleCurrency.Stars:
                    _forStars = !selected;
                    break;
                case GiftResaleCurrency.Grams:
                    _forGrams = !selected;
                    break;
                default:
                    _forFragment = !selected;
                    break;
            }

            return true;
        }

        public void SetStarsOnly(bool starsOnly)
        {
            _forStars = IsStarsAvailable;
            _forGrams = !starsOnly && IsGramsAvailable;
            _forFragment = !starsOnly && IsFragmentAvailable;
        }
    }

    public partial class ResoldGiftsCollection : IncrementalCollection<GiftForResale>
    {
        private readonly IClientService _clientService;
        private readonly IResoldGiftsPopup _popup;
        private readonly long _giftId;

        private readonly GiftForResaleOrder _order;
        private readonly Vector<UpgradedGiftAttributeId> _attributes;

        // Copied rather than read from the currencies, which change under the next collection.
        private readonly bool _forCrafting;
        private readonly bool _forStars;
        private readonly bool _forGrams;
        private readonly bool _forFragment;
        private readonly bool _hasSource;

        private string _nextOffset = string.Empty;

        public ResoldGiftsCollection(IClientService clientService, IResoldGiftsPopup popup, long giftId, GiftForResaleOrder order, Vector<UpgradedGiftAttributeId> attributes, GiftResaleCurrencies currencies)
        {
            _clientService = clientService;
            _popup = popup;
            _giftId = giftId;
            _order = order;
            _attributes = attributes;

            _forCrafting = currencies.IsCrafting;
            _forStars = currencies.ForStars;
            _forGrams = currencies.ForGrams;
            _forFragment = currencies.ForFragment;
            _hasSource = currencies.HasSource;
        }

        public ResoldGiftsCollection(IClientService clientService, IResoldGiftsPopup popup, long giftId, GiftResaleCurrencies currencies)
            : this(clientService, popup, giftId, new GiftForResaleOrderPrice(), Array.Empty<UpgradedGiftAttributeId>(), currencies)
        {
        }

        protected override async Task<IncrementalLoadResult> OnLoadMoreItemsAsync(uint count)
        {
            var totalCount = 0u;
            var hasMoreItems = false;

            if (!_hasSource)
            {
                _popup.UpdateItems(this, new GiftsForResale(0, Array.Empty<GiftForResale>(), Array.Empty<UpgradedGiftModelCount>(), Array.Empty<UpgradedGiftSymbolCount>(), Array.Empty<UpgradedGiftBackdropCount>(), string.Empty), _attributes.Empty());
                return new IncrementalLoadResult(0, false);
            }

            var firstPage = _nextOffset.Length == 0;

            var response = await _clientService.SendAsync(new SearchGiftsForResale(_giftId, _order, _forCrafting, _forStars, _forGrams, _forFragment, _attributes, _nextOffset, 24));
            if (response is GiftsForResale gifts)
            {
                foreach (var gift in gifts.Gifts)
                {
                    Add(gift);
                    totalCount++;
                }

                _popup.UpdateItems(this, gifts, firstPage && _attributes.Empty());

                _nextOffset = gifts.NextOffset;
                hasMoreItems = gifts.NextOffset.Length > 0;
            }
            else
            {
                _nextOffset = string.Empty;
                hasMoreItems = false;
            }

            return new IncrementalLoadResult(totalCount, hasMoreItems);
        }

        public GiftForResaleOrder Order => _order;
    }

    public sealed partial class ResoldGiftsPopup : ModalPopup, IResoldGiftsPopup
    {
        private readonly IClientService _clientService;
        private readonly INavigationService _navigationService;
        private readonly IEventAggregator _aggregator;
        private readonly IWalletService _wallet;

        private readonly long _giftId;
        private readonly int _resaleCount;
        private readonly MessageSender _receiverId;

        private readonly GiftResaleCurrencies _currencies;

        private ResoldGiftsCollection _gifts;
        private int _totalCount;
        private bool _loading = true;

        private ResoldGiftFilterManager _models;
        private ResoldGiftFilterManager _backdrops;
        private ResoldGiftFilterManager _symbols;

        private MenuFlyout _orderFlyout;
        private bool _keepOrderFlyoutOpen;

        public ResoldGiftsPopup(IClientService clientService, INavigationService navigationService, AvailableGift gift, MessageSender receiverId)
            : this(clientService, navigationService, gift.Gift.Id, gift.Title, gift.ResaleCount, receiverId)
        {
        }

        public ResoldGiftsPopup(IClientService clientService, INavigationService navigationService, UpgradedGift gift, UpgradedGiftValueInfo valueInfo, MessageSender receiverId)
            : this(clientService, navigationService, gift.RegularGiftId, gift.Title, valueInfo.TelegramListedGiftCount, receiverId)
        {
        }

        private ResoldGiftsPopup(IClientService clientService, INavigationService navigationService, long giftId, string title, int resaleCount, MessageSender receiverId)
        {
            InitializeComponent();

            _clientService = clientService;
            _navigationService = navigationService;
            _aggregator = navigationService.Session.Resolve<IEventAggregator>();
            _wallet = navigationService.Session.Resolve<IWalletService>();

            _giftId = giftId;
            _resaleCount = resaleCount;
            _receiverId = receiverId;
            _totalCount = resaleCount;

            Title = title;
            UpdateSubtitle();

            OrderIcon.Text = Icons.DollarArrowUp16;
            OrderText.Text = Strings.ResellGiftFilterSortPriceShort;
            ModelButton.Content = Strings.Gift2ResaleFilterModel;
            BackdropButton.Content = Strings.Gift2ResaleFilterBackdrop;
            SymbolButton.Content = Strings.Gift2ResaleFilterSymbol;

            _currencies = new GiftResaleCurrencies(clientService, receiverId);
            _gifts = new ResoldGiftsCollection(clientService, this, giftId, _currencies);
            ScrollingHost.ItemsSource = _gifts;
            UpdateStarsOnly();
            UpdateFiltersRoot();
            UpdateBalance();

            Opened += OnOpened;
        }

        protected override void OnLoaded()
        {
            base.OnLoaded();

            _aggregator.Subscribe<UpdateOwnedStarCount>(this, Handle)
                .Subscribe<UpdateOwnedGramCount>(Handle)
                .Subscribe<UpdateWalletState>(Handle);

            // The wallet holds its balance only once something restored it, and the Grams line
            // counts it.
            if (_clientService.Options.CanUseTonWallet)
            {
                RestoreWalletAsync();
            }
        }

        protected override void OnUnloaded()
        {
            _aggregator.Unsubscribe(this);

            base.OnUnloaded();
        }

        private async void RestoreWalletAsync()
        {
            await _wallet.RestoreAsync();
            UpdateBalance();
        }

        private void Handle(UpdateOwnedStarCount update)
        {
            this.BeginOnUIThread(UpdateBalance);
        }

        private void Handle(UpdateOwnedGramCount update)
        {
            this.BeginOnUIThread(UpdateBalance);
        }

        private void Handle(UpdateWalletState update)
        {
            this.BeginOnUIThread(UpdateBalance);
        }

        private void OnOpened(ModalPopup sender, ModalPopupOpenedEventArgs args)
        {
            ShowHideSkeleton();
        }

        public void UpdateItems(ResoldGiftsCollection sender, GiftsForResale gifts, bool updateFilters)
        {
            if (sender != _gifts)
            {
                return;
            }

            // Replaced even when empty: a source that was just picked can have no listings, and the
            // counts of the one before must not stay.
            if (updateFilters)
            {
                _models = new ResoldGiftFilterManager(_clientService, this, ModelButton, gifts.Models);
                _backdrops = new ResoldGiftFilterManager(_clientService, this, BackdropButton, gifts.Backdrops);
                _symbols = new ResoldGiftFilterManager(_clientService, this, SymbolButton, gifts.Symbols);
            }

            _loading = false;
            _totalCount = gifts.TotalCount;

            UpdateSubtitle();
            UpdateFiltersRoot();
            UpdateEmptyState();
        }

        private void UpdateSubtitle()
        {
            Subtitle.Text = _totalCount > 0
                ? Locale.Declension(Strings.R.Gift2ResaleCount, _totalCount)
                : Strings.Gift2ResaleNoCount;
        }

        /// <summary>
        /// Shown from 12 listings on, and always while the filters are the only way to listings the
        /// market doesn't open with: Fragment's, or an option that starts unticked. Never hidden
        /// once shown.
        /// </summary>
        private void UpdateFiltersRoot()
        {
            if (_totalCount > 12 || _currencies.IsFragmentAvailable || _currencies.HasSourceOffByDefault)
            {
                FiltersRoot.Visibility = Visibility.Visible;
            }
            else if (FiltersRoot.Visibility == Visibility.Visible)
            {
                return;
            }
            else
            {
                FiltersRoot.Visibility = Visibility.Collapsed;
            }
        }

        private bool HasAttributeFilters => _models?.HasFilter == true || _backdrops?.HasFilter == true || _symbols?.HasFilter == true;

        private void UpdateEmptyState()
        {
            var empty = !_loading && _gifts.Count == 0;

            EmptyRoot.Visibility = empty
                ? Visibility.Visible
                : Visibility.Collapsed;

            ClearFiltersRoot.Visibility = HasAttributeFilters && (_loading || _totalCount > 0)
                ? Visibility.Visible
                : Visibility.Collapsed;

            ShowHideSkeleton();
        }

        private bool _skeletonCollapsed = true;

        private void ShowHideSkeleton()
        {
            if (_skeletonCollapsed && _loading && _gifts.Count == 0)
            {
                _skeletonCollapsed = false;
                ShowSkeleton();
            }
            else if (_skeletonCollapsed is false && (_gifts.Count > 0 || !_loading))
            {
                _skeletonCollapsed = true;
                VisualUtilities.HideSkeleton(ScrollingHost);
            }
        }

        private void ShowSkeleton()
        {
            var size = ScrollingHost.ActualSize;
            var itemHeight = 136 + 4;
            var itemWidth = (size.X - 4) / 3;

            var rows = Math.Min(_resaleCount / 3, Math.Ceiling(size.Y / itemHeight));
            var shapes = new List<CanvasGeometry>();

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    shapes.Add(CanvasGeometry.CreateRoundedRectangle(null, 4 + j * itemWidth, 4 + itemHeight * i, itemWidth - 4, itemHeight - 4, 4, 4));
                }
            }

            VisualUtilities.SetSkeleton(ScrollingHost, size, shapes.ToArray());
        }

        private async void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is GiftForResale gift)
            {
                var receivedGift = new ReceivedGift(gift.ReceivedGiftId, null, null, 0, false, false, false, false, false, false, false, 0, new SentGiftUpgraded(gift.Gift), Array.Empty<int>(), 0, 0, false, 0, 0, 0, 0, 0, string.Empty, 0);

                var confirm = await _navigationService.ShowPopupAsync(new ReceivedGiftPopup(_clientService, _navigationService, receivedGift, gift.Gift.OwnerId, _receiverId));
                if (confirm != ModalPopupResult.Primary)
                {
                    return;
                }

                // A gift bought for someone else is sent, and the list is done with; one bought
                // for yourself only leaves the list, and the count with it.
                if (_receiverId != null && !_receiverId.IsUser(_clientService.Options.MyId))
                {
                    Hide(ModalPopupResult.Primary);
                }
                else if (_gifts.Remove(gift))
                {
                    _totalCount = Math.Max(0, _totalCount - 1);

                    UpdateSubtitle();
                    UpdateEmptyState();
                }
            }
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }
            else if (args.ItemContainer.ContentTemplateRoot is ReceivedGiftCell receivedGiftCell && args.Item is GiftForResale gift)
            {
                receivedGiftCell.UpdateGift(_clientService, gift);
            }

            args.Handled = true;
        }

        private void Order_Click(object sender, RoutedEventArgs e)
        {
            var flyout = new MenuFlyout();
            flyout.CreateFlyoutItem(UpdateOrder, new GiftForResaleOrderPrice(), Strings.ResellGiftFilterSortPrice, Icons.DollarArrowUp);
            flyout.CreateFlyoutItem(UpdateOrder, new GiftForResaleOrderPriceChangeDate(), Strings.ResellGiftFilterSortDate, Icons.CalendarArrowUp);
            flyout.CreateFlyoutItem(UpdateOrder, new GiftForResaleOrderNumber(), Strings.ResellGiftFilterSortNumber, Icons.NumberSymbolArrowUp);

            // A single option shown can't be unticked, so there is nothing to choose.
            if (_currencies.AvailableCount > 1)
            {
                flyout.CreateFlyoutSeparator();

                CreateCurrencyItem(flyout, GiftResaleCurrency.Grams, Strings.GiftResaleFilterForTon);
                CreateCurrencyItem(flyout, GiftResaleCurrency.Stars, Strings.GiftResaleFilterForStars);
                CreateCurrencyItem(flyout, GiftResaleCurrency.Fragment, Strings.GiftResaleFilterFromFragment);
            }

            _orderFlyout = flyout;

            flyout.Closing += OrderFlyout_Closing;
            flyout.Closed += OrderFlyout_Closed;
            flyout.ShowAt(OrderButton, FlyoutPlacementMode.Bottom);
        }

        private void OrderFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
        {
            // Several options are often picked at once: a toggle leaves the menu open, an order closes it.
            if (_keepOrderFlyoutOpen)
            {
                _keepOrderFlyoutOpen = false;
                args.Cancel = true;
            }
        }

        private void OrderFlyout_Closed(object sender, object e)
        {
            if (sender is MenuFlyout flyout)
            {
                flyout.Closing -= OrderFlyout_Closing;
                flyout.Closed -= OrderFlyout_Closed;
            }

            _orderFlyout = null;
            _keepOrderFlyoutOpen = false;
        }

        private void CreateCurrencyItem(MenuFlyout flyout, GiftResaleCurrency currency, string text)
        {
            if (!_currencies.IsAvailable(currency))
            {
                return;
            }

            var toggle = new ToggleMenuFlyoutItem();
            toggle.Text = text;
            toggle.IsChecked = _currencies.IsSelected(currency);
            toggle.CommandParameter = currency;
            toggle.Command = new RelayCommand<GiftResaleCurrency>(ToggleCurrency);

            flyout.Items.Add(toggle);
        }

        private void ToggleCurrency(GiftResaleCurrency currency)
        {
            _keepOrderFlyoutOpen = _orderFlyout != null;

            if (_currencies.Toggle(currency))
            {
                UpdateItems(_gifts.Order, GetAttributes());
                UpdateStarsOnly();
            }

            // The toggle flips itself on click, the last ticked one included, which stays ticked.
            if (_orderFlyout != null)
            {
                foreach (var item in _orderFlyout.Items)
                {
                    if (item is ToggleMenuFlyoutItem toggle && toggle.CommandParameter is GiftResaleCurrency value)
                    {
                        toggle.IsChecked = _currencies.IsSelected(value);
                    }
                }
            }
        }

        private void UpdateStarsOnly()
        {
            if (_currencies.CanShowStarsOnly)
            {
                StarsOnly.IsChecked = _currencies.IsStarsOnly;
                StarsOnlyRoot.Visibility = Visibility.Visible;
            }
            else
            {
                StarsOnlyRoot.Visibility = Visibility.Collapsed;
            }
        }

        private void StarsOnly_Click(object sender, RoutedEventArgs e)
        {
            _currencies.SetStarsOnly(StarsOnly.IsChecked == true);
            UpdateItems(_gifts.Order, GetAttributes());
        }

        private void UpdateOrder(GiftForResaleOrder order)
        {
            UpdateItems(order, GetAttributes());

            OrderText.Text = order switch
            {
                GiftForResaleOrderNumber => Strings.ResellGiftFilterSortNumberShort,
                GiftForResaleOrderPriceChangeDate => Strings.ResellGiftFilterSortDateShort,
                _ => Strings.ResellGiftFilterSortPriceShort
            };

            OrderIcon.Text = order switch
            {
                GiftForResaleOrderNumber => Icons.NumberSymbolArrowUp16,
                GiftForResaleOrderPriceChangeDate => Icons.CalendarArrowUp16,
                _ => Icons.DollarArrowUp16
            };
        }

        private void Model_Click(object sender, RoutedEventArgs e)
        {
            _models?.ShowAt();
        }

        private void Backdrop_Click(object sender, RoutedEventArgs e)
        {
            _backdrops?.ShowAt();
        }

        private void Symbol_Click(object sender, RoutedEventArgs e)
        {
            _symbols?.ShowAt();
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            ResetAttributes();
            UpdateItems(_gifts.Order, GetAttributes());
        }

        private void EmptyClear_Click(object sender, RoutedEventArgs e)
        {
            // With nothing to clear, what is empty is the options the market opens with: all of
            // those shown instead, or one that starts unticked could not be reached from here.
            var nothingToReset = !HasAttributeFilters && !_currencies.HasChanges;

            ResetAttributes();

            if (nothingToReset)
            {
                _currencies.PickAll();
            }
            else
            {
                _currencies.Reset();
            }

            UpdateStarsOnly();
            UpdateItems(_gifts.Order, GetAttributes());
        }

        private void ResetAttributes()
        {
            _models?.Reset();
            _backdrops?.Reset();
            _symbols?.Reset();
        }

        public void UpdateAttributes()
        {
            UpdateItems(_gifts.Order, GetAttributes());
        }

        public void UpdateItems(GiftForResaleOrder order, Vector<UpgradedGiftAttributeId> attributes)
        {
            _loading = true;
            _gifts = new ResoldGiftsCollection(_clientService, this, _giftId, order, attributes, _currencies);
            ScrollingHost.ItemsSource = _gifts;
            UpdateEmptyState();
        }

        private Vector<UpgradedGiftAttributeId> GetAttributes()
        {
            var attributes = new MutableVector<UpgradedGiftAttributeId>();

            if (_models != null)
            {
                attributes.AddRange(_models.GetAttributes());
            }

            if (_backdrops != null)
            {
                attributes.AddRange(_backdrops.GetAttributes());
            }

            if (_symbols != null)
            {
                attributes.AddRange(_symbols.GetAttributes());
            }

            return attributes;
        }

        #region Balance

        /// <summary>
        /// The Grams that pay for a listing: the earnings, and the wallet's balance once it is known.
        /// </summary>
        private long GetGramBalance()
        {
            var grams = Math.Max(0, _clientService.OwnedGramCount);

            if (_clientService.Options.CanUseTonWallet && _wallet.State.HasWallet)
            {
                grams += (long)BigInteger.Max(0, _wallet.State.BalanceNanograms);
            }

            return grams;
        }

        private void UpdateBalance()
        {
            var text = Icons.Star14 + " " + _clientService.OwnedStarCount.ToValue();

            var grams = GetGramBalance();
            if (grams > 0)
            {
                text += "  " + Icons.Gram14 + " " + GiftHelper.FormatGramValue(grams);
            }

            BalanceText.Text = text;
        }

        private void Balance_Click(object sender, RoutedEventArgs e)
        {
            var stars = _clientService.OwnedStarCount.IsPositive();
            var grams = GetGramBalance();

            if (stars && grams > 0)
            {
                var flyout = new MenuFlyout();

                var starsItem = flyout.CreateFlyoutItem(OpenStars, Strings.Gift2BalanceStars, Icons.Star);
                starsItem.KeyboardAcceleratorTextOverride = _clientService.OwnedStarCount.ToValue();

                var gramsItem = flyout.CreateFlyoutItem(OpenGrams, Strings.Gift2BalanceGrams, Icons.Gram);
                gramsItem.KeyboardAcceleratorTextOverride = GiftHelper.FormatGramValue(grams);

                flyout.ShowAt(BalanceButton, FlyoutPlacementMode.BottomEdgeAlignedRight);
            }
            else if (grams > 0)
            {
                OpenGrams();
            }
            else
            {
                // No balance at all: the Stars, where they are bought.
                OpenStars();
            }
        }

        private void OpenStars()
        {
            Hide();
            _navigationService.Navigate(typeof(StarsPage));
        }

        private void OpenGrams()
        {
            Hide();

            // The wallet pays for the on-chain listings and is where the earnings are moved.
            if (_clientService.Options.CanUseTonWallet)
            {
                _navigationService.NavigateToWallet();
            }
            else
            {
                _navigationService.Navigate(typeof(GramsPage));
            }
        }

        #endregion
    }
}
