using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Eede.Application.Infrastructure;
using Eede.Domain.Palettes;
using Eede.Presentation.ViewModels.DataEntry;
using Eede.Presentation.Views.DataEntry;
using Moq;
using NUnit.Framework;
using ReactiveUI;
using System.Collections.Generic;
using System.Linq;

namespace Eede.Tests.Presentation.Views.DataEntry;

#nullable enable

[TestFixture]
public class PaletteFormSelectionTests
{
    [Test]
    public void IsSlotSelected_WhenColorMatchesMultipleSlots_ShouldReturnTrueForAllMatchingSlots()
    {
        // Arrange
        var red = new ArgbColor(255, 255, 0, 0);
        var blue = new ArgbColor(255, 0, 0, 255);
        var palette = Palette.Create()
            .Apply(0, red)
            .Apply(1, blue)
            .Apply(5, red)
            .Apply(255, red);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 0, red, false, -1, -1), Is.True);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 1, red, false, -1, -1), Is.False);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 2, red, false, -1, -1), Is.False);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 5, red, false, -1, -1), Is.True);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 255, red, false, -1, -1), Is.True);
        });
    }

    [TestCase((byte)0, (byte)0, (byte)0, (byte)0)]
    [TestCase((byte)0, (byte)255, (byte)0, (byte)0)]
    public void IsSlotSelected_WhenSelectedColorAlphaIsZero_ShouldReturnFalse(byte a, byte r, byte g, byte b)
    {
        // Arrange
        var selected = new ArgbColor(a, r, g, b);
        var palette = Palette.Create().Apply(0, selected);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 0, selected, false, -1, -1), Is.False);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 1, selected, false, -1, -1), Is.False);
        });
    }

    [Test]
    public void IsSlotSelected_WhenAlphaDiffersWithSameRgb_ShouldReturnFalse()
    {
        // Arrange
        var slotColor = new ArgbColor(128, 255, 0, 0);
        var selectedColor = new ArgbColor(255, 255, 0, 0);
        var palette = Palette.Create().Apply(0, slotColor);

        // Act
        bool result = PaletteSelectionOverlay.IsSlotSelected(palette, 0, selectedColor, false, -1, -1);

        // Assert
        Assert.That(result, Is.False);
    }

    [Test]
    public void IsSlotSelected_WhenDragging_ShouldSkipDragStartAndHoverSlots()
    {
        // Arrange
        var red = new ArgbColor(255, 255, 0, 0);
        var palette = Palette.Create()
            .Apply(0, red)
            .Apply(5, red)
            .Apply(10, red);

        // Act & Assert
        Assert.Multiple(() =>
        {
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 0, red, true, 0, 5), Is.False);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 5, red, true, 0, 5), Is.False);
            Assert.That(PaletteSelectionOverlay.IsSlotSelected(palette, 10, red, true, 0, 5), Is.True);
        });
    }

    [AvaloniaTest]
    public void PaletteForm_SelectedColorChange_ShouldUpdateOverlayWithoutRecreatingBitmap()
    {
        // Arrange
        var form = new PaletteForm();
        var window = new Window { Content = form };
        window.Show();
        var initialBitmap = form.PaletteBitmap;
        var targetColor = new ArgbColor(255, 10, 20, 30);

        // Act
        form.SelectedColor = targetColor;
        var overlay = form.GetVisualDescendants().OfType<PaletteSelectionOverlay>().FirstOrDefault();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(form.PaletteBitmap, Is.SameAs(initialBitmap));
            Assert.That(overlay, Is.Not.Null);
            Assert.That(overlay!.IsHitTestVisible, Is.False);
            Assert.That(overlay.SelectedColor, Is.EqualTo(targetColor));
        });
    }

    [AvaloniaTest]
    public void PaletteContainer_SelectedColorBinding_ShouldPropagateAndRenderWithoutException()
    {
        // Arrange
        var repoMock = new Mock<IPaletteRepository>();
        var sessionMock = new Mock<IPaletteSessionRepository>();
        sessionMock.Setup(s => s.LoadAsync()).ReturnsAsync(System.Array.Empty<string>());
        var vm = new PaletteContainerViewModel(repoMock.Object, sessionMock.Object);

        var white = new ArgbColor(255, 255, 255, 255);
        vm.SelectedTab!.Palette = Palette.Create()
            .Apply(0, white)
            .Apply(3, white);

        var container = new PaletteContainer { DataContext = vm };
        var window = new Window
        {
            Width = 400,
            Height = 300,
            Content = container,
            RequestedThemeVariant = ThemeVariant.Light
        };
        window.Show();

        // Act
        vm.SelectedColor = white;

        var form = container.GetVisualDescendants().OfType<PaletteForm>().FirstOrDefault();
        var overlay = container.GetVisualDescendants().OfType<PaletteSelectionOverlay>().FirstOrDefault();

        // Render to RenderTargetBitmap to verify DrawingContext rendering succeeds
        using var rtb = new RenderTargetBitmap(new PixelSize(272, 176), new Vector(96, 96));
        form!.Measure(new Size(272, 176));
        form.Arrange(new Rect(0, 0, 272, 176));
        rtb.Render(form);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(form, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);
            Assert.That(form.SelectedColor, Is.EqualTo(white));
            Assert.That(overlay!.SelectedColor, Is.EqualTo(white));
            Assert.That(overlay.Palette, Is.EqualTo(vm.SelectedTab.Palette));
            Assert.That(form.PointerGradientAppliedCommand, Is.SameAs(vm.ApplyGradientCommand));
        });
    }

    private static Point SlotCenter(int slot)
    {
        return new Point(
            ((slot % 16) * PaletteForm.CELL_WIDTH) + (PaletteForm.CELL_WIDTH / 2.0),
            ((slot / 16) * PaletteForm.CELL_HEIGHT) + (PaletteForm.CELL_HEIGHT / 2.0));
    }

    private static Point SlotPointInWindow(PaletteForm form, Window window, int slot)
    {
        var image = form.GetVisualDescendants().OfType<Image>().First();
        var translated = image.TranslatePoint(SlotCenter(slot), window);
        Assert.That(translated.HasValue, Is.True, "PaletteForm の Image が Window にレイアウトされていること");
        return translated!.Value;
    }

    private static Point OutsidePointInWindow(PaletteForm form, Window window)
    {
        var image = form.GetVisualDescendants().OfType<Image>().First();
        var translated = image.TranslatePoint(new Point(image.Bounds.Width + 20, image.Bounds.Height + 20), window);
        Assert.That(translated.HasValue, Is.True);
        return translated!.Value;
    }

    [AvaloniaTest]
    public void PaletteForm_RightClickWithoutDrag_ExecutesApplyOnReleaseOnly()
    {
        var appliedSlots = new List<int>();
        var gradients = new List<(int Start, int End)>();
        var form = new PaletteForm
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            PointerRightButtonPressedCommand = ReactiveCommand.Create<int>(slot => appliedSlots.Add(slot)),
            PointerGradientAppliedCommand = ReactiveCommand.Create<(int Start, int End)>(args => gradients.Add(args))
        };
        var window = new Window { Width = 320, Height = 240, Content = form };
        window.Show();
        try
        {
            var pt = SlotPointInWindow(form, window, 4);
            window.MouseDown(pt, MouseButton.Right);
            Assert.That(appliedSlots, Is.Empty, "右ボタン押下直後には色配置を発火しないこと");

            window.MouseUp(pt, MouseButton.Right);
            Assert.Multiple(() =>
            {
                Assert.That(appliedSlots, Is.EqualTo(new[] { 4 }));
                Assert.That(gradients, Is.Empty);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void PaletteForm_RightDrag_ShowsLivePreviewWithoutMutatingPaletteAndCommitsOnDrop()
    {
        var appliedSlots = new List<int>();
        var gradients = new List<(int Start, int End)>();
        var startColor = new ArgbColor(255, 200, 0, 0);
        var endColor = new ArgbColor(255, 0, 0, 200);
        var originalPalette = Palette.Create().Apply(2, endColor);

        var form = new PaletteForm
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Palette = originalPalette,
            SelectedColor = startColor,
            PointerRightButtonPressedCommand = ReactiveCommand.Create<int>(slot => appliedSlots.Add(slot)),
            PointerGradientAppliedCommand = ReactiveCommand.Create<(int Start, int End)>(args => gradients.Add(args))
        };
        var window = new Window { Width = 320, Height = 240, Content = form };
        window.Show();
        try
        {
            var overlay = form.GetVisualDescendants().OfType<PaletteSelectionOverlay>().First();
            var pt0 = SlotPointInWindow(form, window, 0);
            var pt2 = SlotPointInWindow(form, window, 2);

            window.MouseDown(pt0, MouseButton.Right);
            window.MouseMove(pt2, RawInputModifiers.RightMouseButton);

            Assert.Multiple(() =>
            {
                Assert.That(form.Palette, Is.SameAs(originalPalette), "ドラッグ中は元の Palette プロパティを書き換えないこと");
                Assert.That(form.CurrentDisplayedPalette.Fetch(0), Is.EqualTo(startColor));
                Assert.That(form.CurrentDisplayedPalette.Fetch(1), Is.EqualTo(new ArgbColor(255, 100, 0, 100)));
                Assert.That(form.CurrentDisplayedPalette.Fetch(2), Is.EqualTo(endColor));
                Assert.That(overlay.IsDragging, Is.True);
                Assert.That(overlay.DragStartSlot, Is.EqualTo(0));
                Assert.That(overlay.HoverSlot, Is.EqualTo(2));
            });

            window.MouseUp(pt2, MouseButton.Right);

            Assert.Multiple(() =>
            {
                Assert.That(gradients, Is.EqualTo(new[] { (0, 2) }));
                Assert.That(appliedSlots, Is.Empty);
                Assert.That(overlay.IsDragging, Is.False);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void PaletteForm_RightDragOutsideOrBackToStart_CancelsAndRestoresDisplay()
    {
        var appliedSlots = new List<int>();
        var gradients = new List<(int Start, int End)>();
        var startColor = new ArgbColor(255, 200, 0, 0);
        var endColor = new ArgbColor(255, 0, 0, 200);
        var originalPalette = Palette.Create().Apply(2, endColor);

        var form = new PaletteForm
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Palette = originalPalette,
            SelectedColor = startColor,
            PointerRightButtonPressedCommand = ReactiveCommand.Create<int>(slot => appliedSlots.Add(slot)),
            PointerGradientAppliedCommand = ReactiveCommand.Create<(int Start, int End)>(args => gradients.Add(args))
        };
        var window = new Window { Width = 320, Height = 240, Content = form };
        window.Show();
        try
        {
            var overlay = form.GetVisualDescendants().OfType<PaletteSelectionOverlay>().First();
            var pt0 = SlotPointInWindow(form, window, 0);
            var pt2 = SlotPointInWindow(form, window, 2);
            var ptOut = OutsidePointInWindow(form, window);

            // 1. 枠外へドラッグしてドロップ -> キャンセル
            window.MouseDown(pt0, MouseButton.Right);
            window.MouseMove(pt2, RawInputModifiers.RightMouseButton);
            Assert.That(form.CurrentDisplayedPalette.Fetch(1), Is.EqualTo(new ArgbColor(255, 100, 0, 100)));

            window.MouseMove(ptOut, RawInputModifiers.RightMouseButton);
            Assert.Multiple(() =>
            {
                Assert.That(form.CurrentDisplayedPalette, Is.SameAs(originalPalette), "枠外では元パレット表示に戻ること");
                Assert.That(overlay.IsDragging, Is.False);
            });

            window.MouseUp(ptOut, MouseButton.Right);
            Assert.Multiple(() =>
            {
                Assert.That(gradients, Is.Empty);
                Assert.That(appliedSlots, Is.Empty);
                Assert.That(form.CurrentDisplayedPalette, Is.SameAs(originalPalette));
            });

            // 2. 別スロットへ動かしてから始点スロットに戻ってドロップ -> キャンセル
            window.MouseDown(pt0, MouseButton.Right);
            window.MouseMove(pt2, RawInputModifiers.RightMouseButton);
            window.MouseMove(pt0, RawInputModifiers.RightMouseButton);
            window.MouseUp(pt0, MouseButton.Right);

            Assert.Multiple(() =>
            {
                Assert.That(gradients, Is.Empty);
                Assert.That(appliedSlots, Is.Empty);
                Assert.That(form.CurrentDisplayedPalette, Is.SameAs(originalPalette));
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void PaletteForm_LeftAndRightDrag_DoNotConflictWithEachOther()
    {
        var fetched = new List<int>();
        var replaced = new List<(int Src, int Dst)>();
        var gradients = new List<(int Start, int End)>();
        var originalPalette = Palette.Create()
            .Apply(0, new ArgbColor(255, 255, 0, 0))
            .Apply(2, new ArgbColor(255, 0, 0, 255));

        var form = new PaletteForm
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Palette = originalPalette,
            SelectedColor = new ArgbColor(255, 0, 255, 0),
            PointerLeftButtonPressedCommand = ReactiveCommand.Create<int>(slot => fetched.Add(slot)),
            PointerColorReplacedCommand = ReactiveCommand.Create<(int Src, int Dst)>(args => replaced.Add(args)),
            PointerGradientAppliedCommand = ReactiveCommand.Create<(int Start, int End)>(args => gradients.Add(args))
        };
        var window = new Window { Width = 320, Height = 240, Content = form };
        window.Show();
        try
        {
            var pt0 = SlotPointInWindow(form, window, 0);
            var pt2 = SlotPointInWindow(form, window, 2);

            // 左ドラッグ中に右ボタン押下/離上が割り込んでも左ドラッグ置換が維持されること
            window.MouseDown(pt0, MouseButton.Left);
            window.MouseMove(pt2, RawInputModifiers.LeftMouseButton);
            Assert.That(form.CurrentDisplayedPalette, Is.SameAs(originalPalette), "左ドラッグ中はグラデーションプレビューしないこと");

            window.MouseDown(pt2, MouseButton.Right, RawInputModifiers.LeftMouseButton | RawInputModifiers.RightMouseButton);
            window.MouseUp(pt2, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            Assert.That(gradients, Is.Empty);

            window.MouseUp(pt2, MouseButton.Left);
            Assert.Multiple(() =>
            {
                Assert.That(replaced, Is.EqualTo(new[] { (0, 2) }));
                Assert.That(gradients, Is.Empty);
                Assert.That(fetched, Is.Empty);
            });

            // 右ドラッグ中に左ボタン押下/離上が割り込んでも右ドラッググラデーションが維持されること
            window.MouseDown(pt0, MouseButton.Right);
            window.MouseMove(pt2, RawInputModifiers.RightMouseButton);
            window.MouseDown(pt2, MouseButton.Left, RawInputModifiers.LeftMouseButton | RawInputModifiers.RightMouseButton);
            window.MouseUp(pt2, MouseButton.Left, RawInputModifiers.RightMouseButton);
            window.MouseUp(pt2, MouseButton.Right);

            Assert.Multiple(() =>
            {
                Assert.That(gradients, Is.EqualTo(new[] { (0, 2) }));
                Assert.That(replaced.Count, Is.EqualTo(1));
                Assert.That(fetched, Is.Empty);
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void PaletteSelectionOverlay_ThemeVariantChange_ShouldRenderWithoutException()
    {
        // Arrange
        var red = new ArgbColor(255, 255, 0, 0);
        var overlay = new PaletteSelectionOverlay
        {
            Width = 272,
            Height = 176,
            Palette = Palette.Create().Apply(0, red),
            SelectedColor = red
        };
        var window = new Window
        {
            Width = 300,
            Height = 200,
            Content = overlay,
            RequestedThemeVariant = ThemeVariant.Light
        };
        window.Show();

        using var rtb = new RenderTargetBitmap(new PixelSize(272, 176), new Vector(96, 96));

        // Act & Assert
        Assert.DoesNotThrow(() =>
        {
            rtb.Render(overlay);
            window.RequestedThemeVariant = ThemeVariant.Dark;
            rtb.Render(overlay);
        });
    }
}
