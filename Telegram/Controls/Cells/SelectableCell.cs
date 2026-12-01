//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls.Cells
{
    public partial class SelectableCell : ControlEx2, IMultipleElement
    {
        private readonly CellSelection _selection = new();

        /// <inheritdoc cref="CellSelection.SetTarget"/>
        protected void SetSelectionTarget(Grid root, FrameworkElement target, float size, float cornerRadius)
        {
            _selection.SetTarget(root, target, size, cornerRadius);
        }

        protected override void OnLoaded()
        {
            _selection.Register();
        }

        protected override void OnUnloaded()
        {
            _selection.Unregister();
        }

        public void UpdateState(bool selected, bool animate, bool multiple)
        {
            _selection.UpdateState(selected, animate);
        }

        #region Stroke

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register("Stroke", typeof(Brush), typeof(SelectableCell), new PropertyMetadata(null, OnStrokeChanged));

        private static void OnStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableCell)d)._selection.SetStroke(e.NewValue as Brush);
        }

        #endregion

        #region SelectionStroke

        public SolidColorBrush SelectionStroke
        {
            get => (SolidColorBrush)GetValue(SelectionStrokeProperty);
            set => SetValue(SelectionStrokeProperty, value);
        }

        public static readonly DependencyProperty SelectionStrokeProperty =
            DependencyProperty.Register("SelectionStroke", typeof(SolidColorBrush), typeof(SelectableCell), new PropertyMetadata(null, OnSelectionStrokeChanged));

        private static void OnSelectionStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableCell)d)._selection.SetSelectionStroke(e.NewValue as SolidColorBrush);
        }

        #endregion
    }
}
