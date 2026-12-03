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
    // Draws a cell's selection: the leading element shrinks into an outline, with a check at its
    // bottom right. Nothing is built until the first selection, because every composition node a
    // row owns is updated on every XAML frame and most rows are never selected.
    public sealed partial class CellSelection
    {
        private Grid _root;
        private FrameworkElement _target;
        private float _size;
        private float _cornerRadius;
        private float _checkInset;

        private bool _selected;
        private bool _connected;

        private Brush _stroke;
        private SolidColorBrush _selectionStroke;
        private CompositionColorSource _strokeBrush;
        private CompositionColorSource _selectionStrokeBrush;

        private Visual _content;
        private ShapeVisual _outline;
        private CompositionRoundedRectangleGeometry _outlineGeometry;
        private ShapeVisual _check;
        private CompositionPathGeometry _checkMark;

        /// <summary>
        /// The target is a square element placed at the top left of the root's padding, and the
        /// selection visuals are hung off the root, so the cell adds no element for them. The check's
        /// top left sits <paramref name="checkInset"/> in from the target's bottom right.
        /// </summary>
        public void SetTarget(Grid root, FrameworkElement target, float size, float cornerRadius, float checkInset = 19)
        {
            _root = root;
            _target = target;
            _size = size;
            _cornerRadius = cornerRadius;
            _checkInset = checkInset;

            _content = null;
            _outline = null;
            _outlineGeometry = null;
            _check = null;
            _checkMark = null;

            if (_selected)
            {
                _selected = false;
                UpdateState(true, false);
            }
        }

        public void SetCornerRadius(float value)
        {
            _cornerRadius = value;

            if (_outlineGeometry != null)
            {
                _outlineGeometry.CornerRadius = new Vector2(value - 1);
            }
        }

        public void SetStroke(Brush value)
        {
            _stroke = value;
            _strokeBrush?.PropertyChanged(value as SolidColorBrush, _connected);
        }

        public void SetSelectionStroke(SolidColorBrush value)
        {
            _selectionStroke = value;
            _selectionStrokeBrush?.PropertyChanged(value, _connected);
        }

        public void Register()
        {
            _connected = true;
            _strokeBrush?.Register();
            _selectionStrokeBrush?.Register();
        }

        public void Unregister()
        {
            _connected = false;
            _strokeBrush?.Unregister();
            _selectionStrokeBrush?.Unregister();
        }

        private void Initialize()
        {
            var compositor = BootStrapper.Current.Compositor;
            var size = _size;

            _strokeBrush ??= new CompositionColorSource(_stroke, _connected);
            _selectionStrokeBrush ??= new CompositionColorSource(_selectionStroke, _connected);

            var outline = compositor.CreateRoundedRectangleGeometry();
            outline.Offset = new Vector2(1);
            outline.Size = new Vector2(size - 2);
            outline.CornerRadius = new Vector2(_cornerRadius - 1);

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
            check.Offset = new Vector3(size - _checkInset, size - _checkInset, 0);
            check.CenterPoint = new Vector3(8);
            check.Scale = new Vector3(0);

            var padding = _root.Padding;

            var container = compositor.CreateContainerVisual();
            container.Offset = new Vector3((float)padding.Left, (float)padding.Top, 0);
            container.Children.InsertAtTop(outlineVisual);
            container.Children.InsertAtTop(check);

            ElementComposition.SetElementChildVisual(_root, container);

            _content = ElementComposition.GetElementVisual(_target);
            _content.CenterPoint = new Vector3(size / 2, size / 2, 0);

            _outline = outlineVisual;
            _outlineGeometry = outline;
            _check = check;
            _checkMark = checkMark;
        }

        public void UpdateState(bool selected, bool animate)
        {
            if (_selected == selected)
            {
                return;
            }

            if (_root == null)
            {
                _selected = selected;
                return;
            }

            if (_check == null)
            {
                Initialize();
            }

            var scale = (_size - 8) / _size;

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

                _content.StartAnimation("Scale", contentScale);
                _outline.StartAnimation("Scale", outlineScale);
                _outline.StartAnimation("Opacity", opacity);
            }
            else
            {
                // A value set directly does not stop an animation that is still running.
                _checkMark.StopAnimation("TrimEnd");
                _check.StopAnimation("Scale");
                _check.StopAnimation("Opacity");
                _content.StopAnimation("Scale");
                _outline.StopAnimation("Scale");
                _outline.StopAnimation("Opacity");

                _checkMark.TrimEnd = selected ? 1 : 0;
                _check.Scale = new Vector3(selected ? 1 : 0);
                _check.Opacity = selected ? 1 : 0;

                _content.Scale = new Vector3(selected ? scale : 1);
                _outline.Scale = new Vector3(selected ? 1 : scale);
                _outline.Opacity = selected ? 1 : 0;
            }

            _selected = selected;
        }
    }
}
