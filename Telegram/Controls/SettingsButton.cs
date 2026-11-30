//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Microsoft.UI.Xaml.Controls;
using System.Collections.Generic;
using System.Numerics;
using Telegram.Controls.Media;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Automation.Provider;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls
{
    public enum SettingsButtonGlyphVisibility
    {
        Auto = -1,
        False = 0,
        True = 1
    }

    public partial class SettingsButton : GlyphButton
    {
        private BadgeButtonAutomationPeer _peer;

        private UIElement GlyphPresenter;
        private ContentPresenter ContentPresenter;
        private UIElement DescriptionPresenter;
        private UIElement BadgePresenter;
        private UIElement Chevron;
        private UIElement Premium;

        public SettingsButton()
        {
            DefaultStyleKey = typeof(SettingsButton);
        }

        protected override void OnApplyTemplate()
        {
            ContentPresenter = GetTemplateChild(nameof(ContentPresenter)) as ContentPresenter;
            BadgePresenter = null;
            UpdateBadgeVisibility();

            if (ComputedIsGlyphVisible is false)
            {
                GlyphPresenter = GetTemplateChild(nameof(GlyphPresenter)) as UIElement;
                GlyphPresenter?.Visibility = Visibility.Collapsed;
            }

            if (ComputedIsDescriptionVisible)
            {
                DescriptionPresenter = GetTemplateChild(nameof(DescriptionPresenter)) as UIElement;
                DescriptionPresenter?.Visibility = Visibility.Visible;
            }

            if (IsChevronVisible)
            {
                Chevron = GetTemplateChild(nameof(Chevron)) as UIElement;
                Chevron?.Visibility = Visibility.Visible;
            }

            if (IsPremiumVisible)
            {
                Premium = GetTemplateChild(nameof(Premium)) as UIElement;
                Premium?.Visibility = Visibility.Visible;

                Grid.SetColumnSpan(ContentPresenter, 1);
            }

            base.OnApplyTemplate();
        }

        #region Badge

        public object Badge
        {
            get => GetValue(BadgeProperty);
            set => SetValue(BadgeProperty, value);
        }

        public static readonly DependencyProperty BadgeProperty =
            DependencyProperty.Register("Badge", typeof(object), typeof(SettingsButton), new PropertyMetadata(null, OnBadgeChanged));

        private static void OnBadgeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var sender = (SettingsButton)d;
            sender.OnBadgeChanged(e.NewValue, e.OldValue);

            // BadgeLabel shares this callback and is never drawn.
            if (e.Property == BadgeProperty)
            {
                sender.UpdateBadgeVisibility();
                sender.AnimateBadge();
            }
        }

        // Realized only once there is a badge to show. A ContentPresenter templated by a
        // ContentControl binds its Content to the parent's when it applies its template with
        // Content never set, which would steal the button's content - and throw, if that is an
        // element. A null Badge never sets it: the presenter drops null over null. Realizing it
        // with a badge in hand means Content has been set before it can apply its template.
        private void UpdateBadgeVisibility()
        {
            var visible = ComputedIsBadgeVisible;
            if (visible && BadgePresenter == null)
            {
                BadgePresenter = GetTemplateChild(nameof(BadgePresenter)) as UIElement;
            }

            BadgePresenter?.Visibility = visible
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private bool ComputedIsBadgeVisible => BadgeVisibility == Visibility.Visible && (Badge is string badge ? badge.Length > 0 : Badge != null);

        // Only a change on a button already on screen animates: values bound while the page is
        // being built arrive before Loaded and appear with it.
        private void AnimateBadge()
        {
            if (BadgePresenter == null || !IsLoaded)
            {
                return;
            }

            // Enabled here rather than in OnApplyTemplate so that the many buttons whose badge
            // never changes don't pay for a handout visual.
            ElementCompositionPreview.SetIsTranslationEnabled(BadgePresenter, true);

            var visual = ElementComposition.GetElementVisual(BadgePresenter);
            var compositor = visual.Compositor;

            var opacity = compositor.CreateScalarKeyFrameAnimation();
            opacity.InsertKeyFrame(0, 0);
            opacity.InsertKeyFrame(1, 1);
            opacity.Duration = Constants.FastAnimation;

            var translation = compositor.CreateVector3KeyFrameAnimation();
            translation.InsertKeyFrame(0, new Vector3(0, 6, 0));
            translation.InsertKeyFrame(1, Vector3.Zero);
            translation.Duration = Constants.FastAnimation;

            visual.StartAnimation("Opacity", opacity);
            visual.StartAnimation("Translation", translation);
        }

        private void OnBadgeChanged(object newValue, object oldValue)
        {
            if (_peer != null && (newValue is string || newValue is null))
            {
                var newText = newValue?.ToString() ?? string.Empty;
                var oldText = oldValue?.ToString() ?? string.Empty;

                _peer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, oldText, newText);
            }
        }

        #endregion

        #region BadgeTemplate

        public DataTemplate BadgeTemplate
        {
            get => (DataTemplate)GetValue(BadgeTemplateProperty);
            set => SetValue(BadgeTemplateProperty, value);
        }

        public static readonly DependencyProperty BadgeTemplateProperty =
            DependencyProperty.Register("BadgeTemplate", typeof(DataTemplate), typeof(SettingsButton), new PropertyMetadata(null));

        #endregion

        #region BadgeVisibility

        public Visibility BadgeVisibility
        {
            get => (Visibility)GetValue(BadgeVisibilityProperty);
            set => SetValue(BadgeVisibilityProperty, value);
        }

        public static readonly DependencyProperty BadgeVisibilityProperty =
            DependencyProperty.Register("BadgeVisibility", typeof(Visibility), typeof(SettingsButton), new PropertyMetadata(Visibility.Visible, OnBadgeVisibilityChanged));

        private static void OnBadgeVisibilityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SettingsButton)d).UpdateBadgeVisibility();
        }

        #endregion

        #region BadgeLabel

        public string BadgeLabel
        {
            get => (string)GetValue(BadgeLabelProperty);
            set => SetValue(BadgeLabelProperty, value);
        }

        public static readonly DependencyProperty BadgeLabelProperty =
            DependencyProperty.Register("BadgeLabel", typeof(string), typeof(SettingsButton), new PropertyMetadata(null, OnBadgeChanged));

        #endregion

        #region VerticalBadgeAlignment

        public VerticalAlignment VerticalBadgeAlignment
        {
            get { return (VerticalAlignment)GetValue(VerticalBadgeAlignmentProperty); }
            set { SetValue(VerticalBadgeAlignmentProperty, value); }
        }

        public static readonly DependencyProperty VerticalBadgeAlignmentProperty =
            DependencyProperty.Register(nameof(VerticalBadgeAlignment), typeof(VerticalAlignment), typeof(SettingsButton), new PropertyMetadata(VerticalAlignment.Center));

        #endregion

        #region Description

        public object Description
        {
            get { return (object)GetValue(DescriptionProperty); }
            set { SetValue(DescriptionProperty, value); }
        }

        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register("Description", typeof(object), typeof(SettingsButton), new PropertyMetadata(null, OnDescriptionChanged));

        private static void OnDescriptionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var sender = d as SettingsButton;
            if (sender?.DescriptionPresenter != null || sender.ComputedIsDescriptionVisible)
            {
                sender.DescriptionPresenter ??= sender.GetTemplateChild(nameof(sender.DescriptionPresenter)) as UIElement;

                sender.DescriptionPresenter?.Visibility = sender.ComputedIsDescriptionVisible
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        #endregion

        #region IsDescriptionVisible

        public bool ComputedIsDescriptionVisible => Description is string description ? !string.IsNullOrEmpty(description) : Description != null;

        #endregion

        #region IconSource

        public IAnimatedVisualSource2 IconSource
        {
            get { return (IAnimatedVisualSource2)GetValue(IconSourceProperty); }
            set { SetValue(IconSourceProperty, value); }
        }

        public static readonly DependencyProperty IconSourceProperty =
            DependencyProperty.Register("IconSource", typeof(IAnimatedVisualSource2), typeof(SettingsButton), new PropertyMetadata(null));

        #endregion

        #region IsGlyphVisible

        public SettingsButtonGlyphVisibility IsGlyphVisible
        {
            get { return (SettingsButtonGlyphVisibility)GetValue(IsGlyphVisibleProperty); }
            set { SetValue(IsGlyphVisibleProperty, value); }
        }

        public static readonly DependencyProperty IsGlyphVisibleProperty =
            DependencyProperty.Register("IsGlyphVisible", typeof(SettingsButtonGlyphVisibility), typeof(SettingsButton), new PropertyMetadata(SettingsButtonGlyphVisibility.Auto, OnGlyphVisibleChanged));

        private static void OnGlyphVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var sender = d as SettingsButton;
            if (sender?.GlyphPresenter != null || !sender.ComputedIsGlyphVisible)
            {
                sender.GlyphPresenter ??= sender.GetTemplateChild(nameof(sender.GlyphPresenter)) as UIElement;

                sender.GlyphPresenter?.Visibility = sender.ComputedIsGlyphVisible
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        public bool ComputedIsGlyphVisible
        {
            get
            {
                var visible = IsGlyphVisible;
                if (visible == SettingsButtonGlyphVisibility.Auto)
                {
                    return !string.IsNullOrEmpty(Glyph);
                }

                return visible == SettingsButtonGlyphVisibility.True;
            }
        }

        #endregion

        #region IsPremiumVisible

        public bool IsPremiumVisible
        {
            get { return (bool)GetValue(IsPremiumVisibleProperty); }
            set { SetValue(IsPremiumVisibleProperty, value); }
        }

        public static readonly DependencyProperty IsPremiumVisibleProperty =
            DependencyProperty.Register("IsPremiumVisible", typeof(bool), typeof(SettingsButton), new PropertyMetadata(false, OnPremiumVisibleChanged));

        private static void OnPremiumVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var sender = d as SettingsButton;
            if (sender?.Premium != null || (bool)e.NewValue)
            {
                sender.Premium ??= sender.GetTemplateChild(nameof(sender.Premium)) as UIElement;

                if (sender.Premium != null)
                {
                    sender.Premium.Visibility = (bool)e.NewValue
                        ? Visibility.Visible
                        : Visibility.Collapsed;

                    Grid.SetColumnSpan(sender.ContentPresenter, (bool)e.NewValue ? 1 : 2);
                }
            }
        }

        #endregion

        #region IsChevronVisible

        public bool IsChevronVisible
        {
            get { return (bool)GetValue(IsChevronVisibleProperty); }
            set { SetValue(IsChevronVisibleProperty, value); }
        }

        public static readonly DependencyProperty IsChevronVisibleProperty =
            DependencyProperty.Register("IsChevronVisible", typeof(bool), typeof(SettingsButton), new PropertyMetadata(false, OnChevronVisibleChanged));

        private static void OnChevronVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var sender = d as SettingsButton;
            if (sender?.Chevron != null || (bool)e.NewValue)
            {
                sender.Chevron ??= sender.GetTemplateChild(nameof(sender.Chevron)) as UIElement;

                sender.Chevron?.Visibility = (bool)e.NewValue
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        #endregion

        #region ChevronGlyph

        public string ChevronGlyph
        {
            get { return (string)GetValue(ChevronGlyphProperty); }
            set { SetValue(ChevronGlyphProperty, value); }
        }

        public static readonly DependencyProperty ChevronGlyphProperty =
            DependencyProperty.Register("ChevronGlyph", typeof(string), typeof(SettingsButton), new PropertyMetadata(Icons.ChevronRight16));

        #endregion

        protected override void OnKeyDown(KeyRoutedEventArgs e)
        {
            // Handled here rather than by the ListView some of these buttons sit in, because its
            // own arrow navigation stops at the last item and the set continues past it.
            if (e.Key is VirtualKey.Up or VirtualKey.Down)
            {
                var sibling = SettingsButtonSet.Sibling(this, e.Key == VirtualKey.Down);
                if (sibling != null && sibling.Focus(FocusState.Keyboard))
                {
                    e.Handled = true;
                    return;
                }
            }

            base.OnKeyDown(e);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return _peer ??= new BadgeButtonAutomationPeer(this);
        }
    }

    public partial class BadgeButtonWithImage : SettingsButton
    {


        public ImageSource ImageSource
        {
            get => (ImageSource)GetValue(ImageSourceProperty);
            set => SetValue(ImageSourceProperty, value);
        }

        // Using a DependencyProperty as the backing store for ImageSource.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ImageSourceProperty =
            DependencyProperty.Register("ImageSource", typeof(ImageSource), typeof(BadgeButtonWithImage), new PropertyMetadata(null));


    }

    public partial class BadgeButtonAutomationPeer : ButtonAutomationPeer, IValueProvider
    {
        private readonly SettingsButton _owner;

        public BadgeButtonAutomationPeer(SettingsButton owner) : base(owner)
        {
            _owner = owner;
        }

        protected override object GetPatternCore(PatternInterface patternInterface)
        {
            if (patternInterface == PatternInterface.Value)
            {
                return this;
            }

            return base.GetPatternCore(patternInterface);
        }

        protected override IList<AutomationPeer> GetChildrenCore()
        {
            return null;
        }

        protected override string GetFullDescriptionCore()
        {
            if (_owner.Description is FrameworkElement element)
            {
                var peer = FrameworkElementAutomationPeer.FromElement(element);
                if (peer != null)
                {
                    return peer.GetName();
                }
            }

            return _owner.Description?.ToString() ?? string.Empty;
        }

        // Both fall back to the attached property, which is zero unless the page declares a set:
        // every other SettingsButton in the app keeps reporting no position at all.
        protected override int GetPositionInSetCore()
        {
            return SettingsButtonSet.TryGetPosition(_owner, out var index, out _)
                ? index + 1
                : base.GetPositionInSetCore();
        }

        protected override int GetSizeOfSetCore()
        {
            return SettingsButtonSet.TryGetPosition(_owner, out _, out var count)
                ? count
                : base.GetSizeOfSetCore();
        }

        public string Value
        {
            get
            {
                if (_owner.Badge is string badge)
                {
                    return badge;
                }

                return _owner.BadgeLabel ?? string.Empty;
            }
        }

        public void SetValue(string value)
        {
        }

        public bool IsReadOnly
        {
            get
            {
                return true;
            }
        }
    }
}
