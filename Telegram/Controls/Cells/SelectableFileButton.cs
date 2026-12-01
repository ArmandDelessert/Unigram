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
    // A cell whose whole row is its file's button.
    public partial class SelectableFileButton : FileButton, IMultipleElement
    {
        private readonly CellSelection _selection = new();

        /// <inheritdoc cref="CellSelection.SetTarget"/>
        protected void SetSelectionTarget(Grid root, FrameworkElement target, float size, float cornerRadius)
        {
            _selection.SetTarget(root, target, size, cornerRadius);
        }

        protected override void OnLoaded()
        {
            base.OnLoaded();
            _selection.Register();
        }

        protected override void OnUnloaded()
        {
            base.OnUnloaded();
            _selection.Unregister();
        }

        public void UpdateState(bool selected, bool animate, bool multiple)
        {
            // While the list is selecting, a press goes through to the row and toggles it.
            IsHitTestVisible = !multiple;
            _selection.UpdateState(selected, animate);
        }

        #region Stroke

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register("Stroke", typeof(Brush), typeof(SelectableFileButton), new PropertyMetadata(null, OnStrokeChanged));

        private static void OnStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableFileButton)d)._selection.SetStroke(e.NewValue as Brush);
        }

        #endregion

        #region SelectionStroke

        public SolidColorBrush SelectionStroke
        {
            get => (SolidColorBrush)GetValue(SelectionStrokeProperty);
            set => SetValue(SelectionStrokeProperty, value);
        }

        public static readonly DependencyProperty SelectionStrokeProperty =
            DependencyProperty.Register("SelectionStroke", typeof(SolidColorBrush), typeof(SelectableFileButton), new PropertyMetadata(null, OnSelectionStrokeChanged));

        private static void OnSelectionStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableFileButton)d)._selection.SetSelectionStroke(e.NewValue as SolidColorBrush);
        }

        #endregion
    }
}
