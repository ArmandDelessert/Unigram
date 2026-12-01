//
// Copyright (c) Fela Ameghino 2015-2026
//
// Distributed under the GNU General Public License v3.0. (See accompanying
// file LICENSE or copy at https://www.gnu.org/licenses/gpl-3.0.txt)
//

using Microsoft.Graphics.Canvas.Geometry;
using System;
using System.Numerics;
using Telegram.Composition;
using Telegram.Navigation;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;

namespace Telegram.Controls.Cells
{
    // A cell that draws its own selection: the leading element shrinks into an outline, with a
    // check at its bottom right. Nothing is built until the first selection, because every
    // composition node a row owns is updated on every XAML frame and most rows are never selected.
    public partial class SelectableCell : ControlEx2, IMultipleElement
    {
        private Grid _selectionRoot;
        private FrameworkElement _selectionTarget;
        private float _selectionSize;
        private float _selectionCornerRadius;

        private bool _selected;

        private Visual _selectionContent;
        private ShapeVisual _selectionOutline;
        private ShapeVisual _check;
        private CompositionPathGeometry _checkMark;

        /// <summary>
        /// The target is a square element placed at the top left of the root's padding, and the
        /// selection visuals are hung off the root, so the cell adds no element for them.
        /// </summary>
        protected void SetSelectionTarget(Grid root, FrameworkElement target, float size, float cornerRadius)
        {
            _selectionRoot = root;
            _selectionTarget = target;
            _selectionSize = size;
            _selectionCornerRadius = cornerRadius;

            _selectionContent = null;
            _selectionOutline = null;
            _check = null;
            _checkMark = null;

            if (_selected)
            {
                _selected = false;
                UpdateState(true, false, false);
            }
        }

        protected override void OnLoaded()
        {
            _strokeBrush?.Register();
            _selectionStrokeBrush?.Register();
        }

        protected override void OnUnloaded()
        {
            _strokeBrush?.Unregister();
            _selectionStrokeBrush?.Unregister();
        }

        private void InitializeSelection()
        {
            var compositor = BootStrapper.Current.Compositor;
            var size = _selectionSize;

            _strokeBrush ??= new CompositionColorSource(Stroke, IsConnected);
            _selectionStrokeBrush ??= new CompositionColorSource(SelectionStroke, IsConnected);

            var outline = compositor.CreateRoundedRectangleGeometry();
            outline.Offset = new Vector2(1);
            outline.Size = new Vector2(size - 2);
            outline.CornerRadius = new Vector2(_selectionCornerRadius - 1);

            var outlineShape = compositor.CreateSpriteShape(outline);
            outlineShape.StrokeBrush = _strokeBrush;
            outlineShape.StrokeThickness = 2;

            var outlineVisual = compositor.CreateShapeVisual();
            outlineVisual.Shapes.Add(outlineShape);
            outlineVisual.Size = new Vector2(size);
            outlineVisual.CenterPoint = new Vector3(size / 2, size / 2, 0);
            outlineVisual.Opacity = 0;

            CanvasGeometry geometry;
            using (var builder = new CanvasPathBuilder(null))
            {
                builder.BeginFigure(new Vector2(5.821f, 9.819f));
                builder.AddLine(new Vector2(7.503f, 12.501f));
                builder.AddLine(new Vector2(14.153f, 6.832f));
                builder.EndFigure(CanvasFigureLoop.Open);
                geometry = CanvasGeometry.CreatePath(builder);
            }

            var checkMark = compositor.CreatePathGeometry();

            using (geometry)
            {
                checkMark.Path = new CompositionPath(geometry);
            }

            var checkMarkShape = compositor.CreateSpriteShape(checkMark);
            checkMarkShape.StrokeThickness = 1.5f;
            checkMarkShape.StrokeBrush = compositor.CreateColorBrush(Colors.White);

            var fill = compositor.CreateEllipseGeometry();
            fill.Radius = new Vector2(8);
            fill.Center = new Vector2(10);

            var fillShape = compositor.CreateSpriteShape(fill);
            fillShape.FillBrush = _strokeBrush;

            // Painted in the background colour, it cuts the check out of the element below.
            var ring = compositor.CreateEllipseGeometry();
            ring.Radius = new Vector2(10);
            ring.Center = new Vector2(10);

            var ringShape = compositor.CreateSpriteShape(ring);
            ringShape.FillBrush = _selectionStrokeBrush;

            var check = compositor.CreateShapeVisual();
            check.Shapes.Add(ringShape);
            check.Shapes.Add(fillShape);
            check.Shapes.Add(checkMarkShape);
            check.Size = new Vector2(20);
            check.Offset = new Vector3(size - 19, size - 19, 0);
            check.CenterPoint = new Vector3(8);
            check.Scale = new Vector3(0);

            var padding = _selectionRoot.Padding;

            var container = compositor.CreateContainerVisual();
            container.Offset = new Vector3((float)padding.Left, (float)padding.Top, 0);
            container.Children.InsertAtTop(outlineVisual);
            container.Children.InsertAtTop(check);

            ElementComposition.SetElementChildVisual(_selectionRoot, container);

            _selectionContent = ElementComposition.GetElementVisual(_selectionTarget);
            _selectionContent.CenterPoint = new Vector3(size / 2, size / 2, 0);

            _selectionOutline = outlineVisual;
            _check = check;
            _checkMark = checkMark;
        }

        public void UpdateState(bool selected, bool animate, bool multiple)
        {
            if (_selected == selected)
            {
                return;
            }

            if (_selectionRoot == null)
            {
                _selected = selected;
                return;
            }

            if (_check == null)
            {
                InitializeSelection();
            }

            var scale = (_selectionSize - 8) / _selectionSize;

            if (animate)
            {
                var compositor = BootStrapper.Current.Compositor;

                var opacity = compositor.CreateScalarKeyFrameAnimation();
                opacity.InsertKeyFrame(selected ? 0 : 1, 0);
                opacity.InsertKeyFrame(selected ? 1 : 0, 1);

                var trim = compositor.CreateScalarKeyFrameAnimation();
                trim.InsertKeyFrame(selected ? 0 : 1, 0);
                trim.InsertKeyFrame(selected ? 1 : 0, 1);
                trim.DelayTime = TimeSpan.FromMilliseconds(trim.Duration.TotalMilliseconds / 2);
                trim.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

                var checkScale = compositor.CreateVector3KeyFrameAnimation();
                checkScale.InsertKeyFrame(selected ? 0 : 1, new Vector3(0));
                checkScale.InsertKeyFrame(selected ? 1 : 0, new Vector3(1));

                _checkMark.StartAnimation("TrimEnd", trim);
                _check.StartAnimation("Scale", checkScale);
                _check.StartAnimation("Opacity", opacity);

                var contentScale = compositor.CreateVector3KeyFrameAnimation();
                contentScale.InsertKeyFrame(selected ? 0 : 1, new Vector3(1));
                contentScale.InsertKeyFrame(selected ? 1 : 0, new Vector3(scale));

                var outlineScale = compositor.CreateVector3KeyFrameAnimation();
                outlineScale.InsertKeyFrame(selected ? 1 : 0, new Vector3(1));
                outlineScale.InsertKeyFrame(selected ? 0 : 1, new Vector3(scale));

                _selectionContent.StartAnimation("Scale", contentScale);
                _selectionOutline.StartAnimation("Scale", outlineScale);
                _selectionOutline.StartAnimation("Opacity", opacity);
            }
            else
            {
                // A value set directly does not stop an animation that is still running.
                _checkMark.StopAnimation("TrimEnd");
                _check.StopAnimation("Scale");
                _check.StopAnimation("Opacity");
                _selectionContent.StopAnimation("Scale");
                _selectionOutline.StopAnimation("Scale");
                _selectionOutline.StopAnimation("Opacity");

                _checkMark.TrimEnd = selected ? 1 : 0;
                _check.Scale = new Vector3(selected ? 1 : 0);
                _check.Opacity = selected ? 1 : 0;

                _selectionContent.Scale = new Vector3(selected ? scale : 1);
                _selectionOutline.Scale = new Vector3(selected ? 1 : scale);
                _selectionOutline.Opacity = selected ? 1 : 0;
            }

            _selected = selected;
        }

        #region Stroke

        private CompositionColorSource _strokeBrush;

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register("Stroke", typeof(Brush), typeof(SelectableCell), new PropertyMetadata(null, OnStrokeChanged));

        private static void OnStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableCell)d)._strokeBrush?.PropertyChanged(e.NewValue as SolidColorBrush, ((SelectableCell)d).IsConnected);
        }

        #endregion

        #region SelectionStroke

        private CompositionColorSource _selectionStrokeBrush;

        public SolidColorBrush SelectionStroke
        {
            get => (SolidColorBrush)GetValue(SelectionStrokeProperty);
            set => SetValue(SelectionStrokeProperty, value);
        }

        public static readonly DependencyProperty SelectionStrokeProperty =
            DependencyProperty.Register("SelectionStroke", typeof(SolidColorBrush), typeof(SelectableCell), new PropertyMetadata(null, OnSelectionStrokeChanged));

        private static void OnSelectionStrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SelectableCell)d)._selectionStrokeBrush?.PropertyChanged(e.NewValue as SolidColorBrush, ((SelectableCell)d).IsConnected);
        }

        #endregion
    }
}
