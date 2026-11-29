using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Eede.Domain.ImageEditing;
using Eede.Domain.ImageEditing.Blending;
using Eede.Domain.ImageEditing.DrawingTools;
using Eede.Domain.Palettes;
using Eede.Domain.SharedKernel;
using Eede.Presentation.Common.Adapters;
using System;
using System.Windows.Input;

namespace Eede.Presentation.Views.DataEntry;

public partial class PaletteForm : UserControl
{
    internal const int CELL_WIDTH = 17;
    internal const int CELL_HEIGHT = 11;

    public static readonly StyledProperty<Palette> PaletteProperty =
        AvaloniaProperty.Register<PaletteForm, Palette>(nameof(Palette), Palette.Create());
    public Palette Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    public static readonly StyledProperty<ArgbColor> SelectedColorProperty =
        AvaloniaProperty.Register<PaletteForm, ArgbColor>(nameof(SelectedColor), default);
    public ArgbColor SelectedColor
    {
        get => GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public static readonly StyledProperty<ICommand?> PointerLeftButtonPressedCommandProperty =
        AvaloniaProperty.Register<DrawableCanvas, ICommand?>(nameof(PointerLeftButtonPressedCommand));
    public ICommand? PointerLeftButtonPressedCommand
    {
        get => GetValue(PointerLeftButtonPressedCommandProperty);
        set => SetValue(PointerLeftButtonPressedCommandProperty, value);
    }

    public static readonly StyledProperty<ICommand?> PointerRightButtonPressedCommandProperty =
        AvaloniaProperty.Register<DrawableCanvas, ICommand?>(nameof(PointerRightButtonPressedCommand));
    public ICommand? PointerRightButtonPressedCommand
    {
        get => GetValue(PointerRightButtonPressedCommandProperty);
        set => SetValue(PointerRightButtonPressedCommandProperty, value);
    }

    public static readonly StyledProperty<ICommand?> PointerColorReplacedCommandProperty =
        AvaloniaProperty.Register<PaletteForm, ICommand?>(nameof(PointerColorReplacedCommand));
    public ICommand? PointerColorReplacedCommand
    {
        get => GetValue(PointerColorReplacedCommandProperty);
        set => SetValue(PointerColorReplacedCommandProperty, value);
    }

    public static readonly StyledProperty<ICommand?> PointerGradientAppliedCommandProperty =
        AvaloniaProperty.Register<PaletteForm, ICommand?>(nameof(PointerGradientAppliedCommand));
    public ICommand? PointerGradientAppliedCommand
    {
        get => GetValue(PointerGradientAppliedCommandProperty);
        set => SetValue(PointerGradientAppliedCommandProperty, value);
    }

    public static readonly StyledProperty<bool> IsRegisterModeProperty =
        AvaloniaProperty.Register<PaletteForm, bool>(nameof(IsRegisterMode), false);
    public bool IsRegisterMode { get => GetValue(IsRegisterModeProperty); set => SetValue(IsRegisterModeProperty, value); }

    private const double DRAG_THRESHOLD = 5.0;
    private const int TOUCH_LONG_PRESS_MS = 450;
    private MouseButton _activeDragButton = MouseButton.None;
    private Point? _dragStartPosition;
    private int _dragStartSlot = -1;
    private int _hoverSlot = -1;
    private bool _isDragging;
    private bool _touchLongPressHandled;
    private DispatcherTimer? _touchLongPressTimer;

    internal Palette CurrentDisplayedPalette { get; private set; } = Palette.Create();

    public PaletteForm()
    {
        InitializeComponent();
        int width = CELL_WIDTH * 16;
        int height = CELL_HEIGHT * 16;
        PaletteBuffer = Picture.CreateEmpty(new PictureSize(width, height));
        panel.Width = width;
        panel.Height = height;
        image.Width = width;
        image.Height = height;
        selectionOverlay.Width = width;
        selectionOverlay.Height = height;
        PaletteBitmap = AvaloniaBitmapAdapter.StaticConvertToBitmap(PaletteBuffer);
        image.Source = PaletteBitmap;
        Refresh();

        _ = this.GetObservable(PaletteProperty).Subscribe(palette =>
        {
            selectionOverlay.Palette = palette;
            Refresh();
        });

        _ = this.GetObservable(SelectedColorProperty).Subscribe(color =>
        {
            selectionOverlay.SelectedColor = color;
        });

        image.PointerPressed += OnCanvasPointerPressed;
        image.PointerMoved += OnCanvasPointerMoved;
        image.PointerReleased += OnCanvasPointerReleased;
        image.PointerCaptureLost += OnCanvasPointerCaptureLost;
    }

    private readonly Picture PaletteBuffer;
    public Bitmap PaletteBitmap;

    private void Refresh()
    {
        if (Palette == null) return;

        bool isRightGradientDrag = _isDragging && _activeDragButton == MouseButton.Right;
        bool showRightGradientPreview = isRightGradientDrag
            && _dragStartSlot >= 0 && _dragStartSlot < Palette.MAX_LENGTH
            && _hoverSlot >= 0 && _hoverSlot < Palette.MAX_LENGTH;

        Palette displayPalette = showRightGradientPreview
            ? Palette.ApplyGradient(_dragStartSlot, SelectedColor, _hoverSlot)
            : Palette;
        CurrentDisplayedPalette = displayPalette;

        Picture Buffer = PaletteBuffer;
        var directBlender = new DirectImageBlender();
        displayPalette.ForEach((color, index) =>
        {
            Drawer drawer = new(Buffer, new PenStyle(directBlender, color, 1));
            int x = index % 16 * CELL_WIDTH;
            int y = index / 16 * CELL_HEIGHT;
            var result = drawer.DrawFillRectangle(new Position(x, y), new Position(x + CELL_WIDTH - 1, y + CELL_HEIGHT - 1));
            Buffer = result.Picture;
        });

        if (_isDragging && (!isRightGradientDrag || showRightGradientPreview))
        {
            if (_dragStartSlot >= 0 && _dragStartSlot < Palette.MAX_LENGTH)
            {
                Buffer = DrawSlotBorder(Buffer, _dragStartSlot, new ArgbColor(255, 255, 255, 0));
            }
            if (_hoverSlot >= 0 && _hoverSlot < Palette.MAX_LENGTH && _hoverSlot != _dragStartSlot)
            {
                Buffer = DrawSlotBorder(Buffer, _hoverSlot, new ArgbColor(255, 0, 255, 255));
            }
        }

        var nextBitmap = AvaloniaBitmapAdapter.StaticConvertToBitmap(Buffer);
        image.Source = nextBitmap;
        PaletteBitmap = nextBitmap;
    }

    private static Picture DrawSlotBorder(Picture buffer, int slot, ArgbColor borderColor)
    {
        int x = slot % 16 * CELL_WIDTH;
        int y = slot / 16 * CELL_HEIGHT;
        Drawer drawer = new(buffer, new PenStyle(new DirectImageBlender(), borderColor, 1));
        return drawer.DrawRectangle(new Position(x, y), new Position(x + CELL_WIDTH - 1, y + CELL_HEIGHT - 1)).Picture;
    }

    private static int GetSlotFromPosition(Point pos)
    {
        int col = (int)Math.Floor(pos.X / CELL_WIDTH);
        int row = (int)Math.Floor(pos.Y / CELL_HEIGHT);
        if (col < 0 || col >= 16 || row < 0 || row >= 16)
        {
            return -1;
        }
        return col + (row * 16);
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Point pos = e.GetPosition(image);
        int number = GetSlotFromPosition(pos);
        if (number < 0) return;

        if (e.Pointer.Type == PointerType.Touch)
        {
            if (_dragStartPosition != null) return;
            HandleTouchPressSlot(number, pos, e.Pointer);
            e.Handled = true;
            return;
        }

        if (_dragStartPosition != null) return;

        PointerPointProperties pointer = e.GetCurrentPoint(image).Properties;
        if (pointer.IsLeftButtonPressed)
        {
            _activeDragButton = MouseButton.Left;
            _dragStartPosition = pos;
            _dragStartSlot = number;
            _hoverSlot = number;
            _isDragging = false;
            e.Pointer.Capture(image);
        }
        else if (pointer.IsRightButtonPressed)
        {
            _activeDragButton = MouseButton.Right;
            _dragStartPosition = pos;
            _dragStartSlot = number;
            _hoverSlot = number;
            _isDragging = false;
            e.Pointer.Capture(image);
        }
    }

    internal void HandleTouchPressSlot(int number, Point pos, IPointer? pointer = null)
    {
        _touchLongPressTimer?.Stop();
        _touchLongPressHandled = false;
        if (IsRegisterMode)
        {
            PointerRightButtonPressedCommand?.Execute(number);
            return;
        }

        _activeDragButton = MouseButton.Left;
        _dragStartPosition = pos;
        _dragStartSlot = number;
        _hoverSlot = number;
        _isDragging = false;
        pointer?.Capture(image);
        _touchLongPressTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(TOUCH_LONG_PRESS_MS), DispatcherPriority.Input, (_, _) => TriggerTouchLongPress());
        _touchLongPressTimer.Start();
    }

    internal bool TriggerTouchLongPress()
    {
        _touchLongPressTimer?.Stop();
        if (_dragStartPosition == null || _isDragging || _dragStartSlot < 0) return false;
        int slot = _dragStartSlot;
        _touchLongPressHandled = true;
        ResetDragState();
        PointerRightButtonPressedCommand?.Execute(slot);
        return true;
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartPosition == null || _dragStartSlot < 0) return;

        Point pos = e.GetPosition(image);
        if (!_isDragging)
        {
            double dx = pos.X - _dragStartPosition.Value.X;
            double dy = pos.Y - _dragStartPosition.Value.Y;
            if ((dx * dx) + (dy * dy) >= DRAG_THRESHOLD * DRAG_THRESHOLD)
            {
                _touchLongPressTimer?.Stop();
                _isDragging = true;
                _hoverSlot = GetSlotFromPosition(pos);
                SyncSelectionOverlayDragState();
                Refresh();
                return;
            }
        }

        if (_isDragging)
        {
            int nextHover = GetSlotFromPosition(pos);
            if (_hoverSlot != nextHover)
            {
                _hoverSlot = nextHover;
                SyncSelectionOverlayDragState();
                Refresh();
            }
        }
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _touchLongPressTimer?.Stop();
        if (e.Pointer.Type == PointerType.Touch && _touchLongPressHandled)
        {
            _touchLongPressHandled = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (_dragStartPosition == null || _dragStartSlot < 0) return;

        bool isLeftRelease = _activeDragButton == MouseButton.Left
            && (e.InitialPressMouseButton == MouseButton.Left || e.Pointer.Type == PointerType.Touch);
        bool isRightRelease = _activeDragButton == MouseButton.Right
            && e.InitialPressMouseButton == MouseButton.Right;

        if (!isLeftRelease && !isRightRelease) return;

        Point pos = e.GetPosition(image);
        int dropSlot = GetSlotFromPosition(pos);
        bool wasDragging = _isDragging;
        int startSlot = _dragStartSlot;

        ResetDragState();
        e.Pointer.Capture(null);

        if (isLeftRelease)
        {
            if (wasDragging)
            {
                Refresh();
                if (dropSlot >= 0 && dropSlot != startSlot)
                {
                    PointerColorReplacedCommand?.Execute((startSlot, dropSlot));
                }
            }
            else
            {
                PointerLeftButtonPressedCommand?.Execute(startSlot);
            }
        }
        else if (isRightRelease)
        {
            if (wasDragging)
            {
                Refresh();
                if (dropSlot >= 0 && dropSlot != startSlot)
                {
                    PointerGradientAppliedCommand?.Execute((startSlot, dropSlot));
                }
            }
            else
            {
                PointerRightButtonPressedCommand?.Execute(startSlot);
            }
        }
    }

    private void OnCanvasPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _touchLongPressTimer?.Stop();
        _touchLongPressHandled = false;
        bool wasDragging = _isDragging;
        ResetDragState();
        if (wasDragging)
        {
            Refresh();
        }
    }

    private void ResetDragState()
    {
        _activeDragButton = MouseButton.None;
        _dragStartPosition = null;
        _dragStartSlot = -1;
        _hoverSlot = -1;
        _isDragging = false;
        SyncSelectionOverlayDragState();
    }

    private void SyncSelectionOverlayDragState()
    {
        bool isRightOutside = _isDragging && _activeDragButton == MouseButton.Right && _hoverSlot < 0;
        selectionOverlay.IsDragging = _isDragging && !isRightOutside;
        selectionOverlay.DragStartSlot = isRightOutside ? -1 : _dragStartSlot;
        selectionOverlay.HoverSlot = isRightOutside ? -1 : _hoverSlot;
    }
}
