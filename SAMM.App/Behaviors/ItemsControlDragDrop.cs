using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;
using System;
using System.Collections;
using System.Linq;

namespace SAMM.App.Behaviors
{
	public class ItemsControlDragDrop : Behavior<ItemsControl>
	{
		public double MinimumDragDistance { get; set; } = 6;

		private Pointer? pointer;
		private int sourceIndex = -1;
		private Point pressPoint;
		private bool isDragging;

		private Control? sourceContainer;
		private OverlayLayer? overlayLayer;
		private Border? dragPreview;
		private Border? dropIndicator;

		protected override void OnAttached()
		{
			base.OnAttached();

			AssociatedObject.PointerPressed += OnPointerPressed;
			AssociatedObject.PointerMoved += OnPointerMoved;
			AssociatedObject.PointerReleased += OnPointerReleased;
		}

		protected override void OnDetaching()
		{
			AssociatedObject.PointerPressed -= OnPointerPressed;
			AssociatedObject.PointerMoved -= OnPointerMoved;
			AssociatedObject.PointerReleased -= OnPointerReleased;

			pointer?.Capture(null);
			ResetDrag();

			base.OnDetaching();
		}

		private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
		{
			if (pointer is not null)
				return;

			sourceContainer = FindItemContainer(e.Source as Visual, out sourceIndex);
			if (sourceContainer is null)
				return;

			pointer = e.Pointer as Pointer;
			pressPoint = e.GetPosition(AssociatedObject);
			isDragging = false;
		}

		private void OnPointerMoved(object? sender, PointerEventArgs e)
		{
			if (pointer == e.Pointer || sourceIndex > 0)
			{
				var point = e.GetPosition(AssociatedObject);
				var dx = point.X - pressPoint.X;
				var dy = point.Y - pressPoint.Y;

				if (!isDragging && Math.Sqrt(dx * dx + dy * dy) >= MinimumDragDistance)
				{
					isDragging = true;
					e.Pointer.Capture(AssociatedObject);
					ShowDragPreview();
					ShowDropIndicator();
				}

				if (isDragging)
				{
					UpdateDragPreview(e);
					UpdateDropIndicator(e);
				}
			}		
		}

		private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
		{
			if (pointer == e.Pointer)
			{
				if (isDragging &&
				TryGetDropTarget(e, out var insertIndex, out _, out _))
				{
					MoveItem(sourceIndex, insertIndex);
				}

				e.Pointer.Capture(null);
				ResetDrag();
			}
		}

		private Control? FindItemContainer(Visual? source, out int index)
		{
			index = -1;

			for (var current = source;
				 current is not null && current != AssociatedObject;
				 current = current.GetVisualParent())
			{
				if (current is Control control)
				{
					index = AssociatedObject.IndexFromContainer(control);
					if (index >= 0)
						return control;
				}
			}

			return null;
		}

		private bool TryGetDropTarget(PointerEventArgs e, out int insertIndex, out Control? targetContainer, out bool insertAfter)
		{
			insertIndex = -1;
			targetContainer = null;
			insertAfter = false;

			foreach (var container in AssociatedObject.GetVisualDescendants().OfType<Control>())
			{
				var itemIndex = AssociatedObject.IndexFromContainer(container);
				if (itemIndex < 0)
					continue;

				var point = e.GetPosition(container);
				if (point.X < 0 || 
					point.Y < 0 ||
					point.X > container.Bounds.Width ||
					point.Y > container.Bounds.Height)
					continue;

				insertAfter = point.Y >= container.Bounds.Height / 2;
				insertIndex = itemIndex + (insertAfter ? 1 : 0);
				targetContainer = container;
				return true;
			}

			return false;
		}

		private IBrush GetBrush(string key)
		{
			if (AssociatedObject.TryFindResource(key, AssociatedObject.ActualThemeVariant, out var resource) && resource is IBrush brush)
				return brush;

			throw new InvalidOperationException(
				$"Resource '{key}' was not found as an IBrush.");
		}

		private void ShowDragPreview()
		{
			if (sourceContainer is null || AssociatedObject.ItemsSource is not IList items || sourceIndex < 0 || sourceIndex >= items.Count)
				return;

			overlayLayer = OverlayLayer.GetOverlayLayer(AssociatedObject);
			if (overlayLayer is null)
				return;

			var presenter = new ContentPresenter
			{
				Content = items[sourceIndex],
				ContentTemplate = AssociatedObject.ItemTemplate,
				IsHitTestVisible = false
			};

			dragPreview = new Border
			{
				Width = sourceContainer.Bounds.Width,
				Height = sourceContainer.Bounds.Height,
				Background = GetBrush("ADVTheme.Brush.Background.Base"),
				BorderBrush = GetBrush("ADVTheme.Brush.Border.Base"),
				BorderThickness = new Thickness(2),
				Opacity = 0.85,
				IsHitTestVisible = false,
				Child = presenter
			};

			overlayLayer.Children.Add(dragPreview);
		}

		private void UpdateDragPreview(PointerEventArgs e)
		{
			if (overlayLayer == null || dragPreview == null)
				return;

			var point = e.GetPosition(overlayLayer);
			Canvas.SetLeft(dragPreview, point.X + 12);
			Canvas.SetTop(dragPreview, point.Y + 12);
		}

		private void ShowDropIndicator()
		{
			if (overlayLayer == null || dropIndicator != null)
				return;

			dropIndicator = new Border
			{
				Height = 2,
				Opacity = 1,
				Background = GetBrush("ADVTheme.Brush.Highlight.Base"),
				IsHitTestVisible = false
			};

			overlayLayer.Children.Add(dropIndicator);
		}

		private void UpdateDropIndicator(PointerEventArgs e)
		{
			if (overlayLayer == null || dropIndicator == null)
				return;

			if (!TryGetDropTarget(e, out _, out var target, out var insertAfter) || target is null)
			{
				dropIndicator.IsVisible = false;
				return;
			}

			var listOrigin = AssociatedObject.TranslatePoint(new Point(0, 0), overlayLayer);

			var targetEdge = target.TranslatePoint(new Point(0, insertAfter ? target.Bounds.Height : 0), overlayLayer);

			if (listOrigin == null || targetEdge == null)
			{
				dropIndicator.IsVisible = false;
				return;
			}

			dropIndicator.IsVisible = true;
			dropIndicator.Width = AssociatedObject.Bounds.Width;

			Canvas.SetLeft(dropIndicator, listOrigin.Value.X);
			Canvas.SetTop(dropIndicator, targetEdge.Value.Y - (dropIndicator.Height / 2));
		}

		private void MoveItem(int oldIndex, int insertIndex)
		{
			if (AssociatedObject.ItemsSource is not IList items ||
				items.IsReadOnly ||
				items.IsFixedSize ||
				oldIndex < 0 ||
				oldIndex >= items.Count)
				return;

			insertIndex = Math.Clamp(insertIndex, 0, items.Count);

			var item = items[oldIndex];
			items.RemoveAt(oldIndex);

			if (oldIndex < insertIndex)
				insertIndex--;

			items.Insert(Math.Clamp(insertIndex, 0, items.Count), item);
		}

		private void ResetDrag()
		{
			if (overlayLayer != null)
			{
				if (dragPreview != null)
					overlayLayer.Children.Remove(dragPreview);

				if (dropIndicator != null)
					overlayLayer.Children.Remove(dropIndicator);
			}

			pointer = null;
			sourceIndex = -1;
			sourceContainer = null;
			overlayLayer = null;
			dragPreview = null;
			dropIndicator = null;
			isDragging = false;
		}
	}
}
