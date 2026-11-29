using System;
using Eede.Domain.Palettes;
using NUnit.Framework;

namespace Eede.Domain.Tests.Palettes
{
    [TestFixture]
    public class PaletteTests
    {
        [Test]
        public void Fetch_ReturnsCorrectColor()
        {
            var palette = Palette.Create();
            var expectedColor = new ArgbColor(0, 0, 0, 0);

            var color = palette.Fetch(0);

            Assert.That(color.EqualsArgb(expectedColor), Is.True);
        }

        [Test]
        public void Fetch_OutOfBounds_ThrowsException()
        {
            var palette = Palette.Create();

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.Fetch(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.Fetch(Palette.MAX_LENGTH));
            });
        }

        [Test]
        public void Apply_ReturnsNewPaletteWithUpdatedColor()
        {
            var palette = Palette.Create();
            var newColor = new ArgbColor(255, 255, 0, 0);

            var updatedPalette = palette.Apply(10, newColor);

            Assert.Multiple(() =>
            {
                Assert.That(updatedPalette, Is.Not.SameAs(palette));
                Assert.That(updatedPalette.Fetch(10).EqualsArgb(newColor), Is.True);
                Assert.That(palette.Fetch(10).EqualsArgb(new ArgbColor(0, 0, 0, 0)), Is.True);
            });
        }

        [Test]
        public void Apply_OutOfBounds_ThrowsException()
        {
            var palette = Palette.Create();
            var newColor = new ArgbColor(255, 255, 0, 0);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.Apply(-1, newColor));
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.Apply(Palette.MAX_LENGTH, newColor));
            });
        }

        [Test]
        public void FromColors_WithInvalidLength_ThrowsInvalidOperationException()
        {
            var tooFew = new ArgbColor[Palette.MAX_LENGTH - 1];
            var tooMany = new ArgbColor[Palette.MAX_LENGTH + 1];

            Assert.Multiple(() =>
            {
                Assert.Throws<InvalidOperationException>(() => Palette.FromColors(tooFew));
                Assert.Throws<InvalidOperationException>(() => Palette.FromColors(tooMany));
            });
        }

        [Test]
        public void Create_InitializesAll256ColorsToTransparent()
        {
            var palette = Palette.Create();
            var transparent = new ArgbColor(0, 0, 0, 0);

            for (int i = 0; i < Palette.MAX_LENGTH; i++)
            {
                Assert.That(palette.Fetch(i).EqualsArgb(transparent), Is.True, $"Index {i} should be transparent");
            }
        }

        [Test]
        public void HasSameColorSet_IgnoresOrderAndEmptyTransparentSlots()
        {
            var red = new ArgbColor(255, 255, 0, 0);
            var blue = new ArgbColor(255, 0, 0, 255);

            var p1 = Palette.Create().Apply(0, red).Apply(1, blue);
            var p2 = Palette.Create().Apply(10, blue).Apply(20, red).Apply(30, red);

            Assert.Multiple(() =>
            {
                Assert.That(p1.HasSameColorSet(p2), Is.True);
                Assert.That(p2.HasSameColorSet(p1), Is.True);
                Assert.That(p1.Equals(p2), Is.False, "スロット位置は異なるため厳密等価性は false");
                Assert.That(Palette.Create().HasSameColorSet(Palette.Create()), Is.False, "空パレット同士は重複判定対象外");
            });
        }

        [Test]
        public void ContainsAllColorsOf_And_IsProperSupersetColorSetOf_WorkAcrossOrders()
        {
            var red = new ArgbColor(255, 255, 0, 0);
            var green = new ArgbColor(255, 0, 255, 0);
            var blue = new ArgbColor(255, 0, 0, 255);

            var small = Palette.Create().Apply(5, blue).Apply(15, red);
            var large = Palette.Create().Apply(0, red).Apply(1, green).Apply(2, blue);
            var empty = Palette.Create();

            Assert.Multiple(() =>
            {
                Assert.That(large.ContainsAllColorsOf(small), Is.True);
                Assert.That(large.IsProperSupersetColorSetOf(small), Is.True);
                Assert.That(small.ContainsAllColorsOf(large), Is.False);
                Assert.That(small.IsProperSupersetColorSetOf(large), Is.False);
                Assert.That(large.IsProperSupersetColorSetOf(large), Is.False);
                Assert.That(large.ContainsAllColorsOf(empty), Is.False, "空パレットは内包判定対象外");
            });
        }

        [Test]
        public void ApplyGradient_ForwardDirection_InterpolatesRgbaLinearly()
        {
            var startColor = new ArgbColor(255, 0, 100, 200);
            var endColor = new ArgbColor(155, 100, 200, 0);
            var palette = Palette.Create().Apply(14, endColor);

            var updated = palette.ApplyGradient(10, startColor, 14);

            Assert.Multiple(() =>
            {
                Assert.That(updated, Is.Not.SameAs(palette));
                Assert.That(updated.Fetch(10), Is.EqualTo(startColor));
                Assert.That(updated.Fetch(11), Is.EqualTo(new ArgbColor(230, 25, 125, 150)));
                Assert.That(updated.Fetch(12), Is.EqualTo(new ArgbColor(205, 50, 150, 100)));
                Assert.That(updated.Fetch(13), Is.EqualTo(new ArgbColor(180, 75, 175, 50)));
                Assert.That(updated.Fetch(14), Is.EqualTo(endColor));
                Assert.That(updated.Fetch(9), Is.EqualTo(new ArgbColor(0, 0, 0, 0)));
                Assert.That(updated.Fetch(15), Is.EqualTo(new ArgbColor(0, 0, 0, 0)));
            });
        }

        [Test]
        public void ApplyGradient_ReverseDirection_InterpolatesFromStartToEnd()
        {
            var startColor = new ArgbColor(255, 255, 0, 0);
            var endColor = new ArgbColor(255, 0, 0, 255);
            var palette = Palette.Create().Apply(2, endColor);

            var updated = palette.ApplyGradient(5, startColor, 2);

            Assert.Multiple(() =>
            {
                Assert.That(updated.Fetch(5), Is.EqualTo(startColor));
                Assert.That(updated.Fetch(4), Is.EqualTo(new ArgbColor(255, 170, 0, 85)));
                Assert.That(updated.Fetch(3), Is.EqualTo(new ArgbColor(255, 85, 0, 170)));
                Assert.That(updated.Fetch(2), Is.EqualTo(endColor));
            });
        }

        [Test]
        public void ApplyGradient_SameSlot_IsEquivalentToApply()
        {
            var color = new ArgbColor(255, 12, 34, 56);
            var palette = Palette.Create();

            var updated = palette.ApplyGradient(7, color, 7);

            Assert.Multiple(() =>
            {
                Assert.That(updated, Is.Not.SameAs(palette));
                Assert.That(updated.Fetch(7), Is.EqualTo(color));
                Assert.That(updated.Equals(palette.Apply(7, color)), Is.True);
            });
        }

        [Test]
        public void ApplyGradient_WhenEndSlotIsTransparent_InterpolatesAlphaToZero()
        {
            var startColor = new ArgbColor(200, 100, 50, 25);
            var palette = Palette.Create(); // スロット 2 は ArgbColor(0, 0, 0, 0)

            var updated = palette.ApplyGradient(0, startColor, 2);

            Assert.Multiple(() =>
            {
                Assert.That(updated.Fetch(0), Is.EqualTo(startColor));
                Assert.That(updated.Fetch(1), Is.EqualTo(new ArgbColor(100, 50, 25, 12)));
                Assert.That(updated.Fetch(2), Is.EqualTo(new ArgbColor(0, 0, 0, 0)));
            });
        }

        [Test]
        public void ApplyGradient_WhenResultMatchesOriginal_ReturnsSameInstance()
        {
            var startColor = new ArgbColor(255, 0, 0, 0);
            var endColor = new ArgbColor(255, 200, 100, 50);
            var palette = Palette.Create().Apply(3, endColor);
            var first = palette.ApplyGradient(1, startColor, 3);

            var second = first.ApplyGradient(1, startColor, 3);
            var sameSlotNoOp = first.ApplyGradient(1, startColor, 1);

            Assert.Multiple(() =>
            {
                Assert.That(second, Is.SameAs(first));
                Assert.That(sameSlotNoOp, Is.SameAs(first));
            });
        }

        [Test]
        public void ApplyGradient_OutOfBounds_ThrowsArgumentOutOfRangeException()
        {
            var palette = Palette.Create();
            var color = new ArgbColor(255, 255, 0, 0);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.ApplyGradient(-1, color, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.ApplyGradient(Palette.MAX_LENGTH, color, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.ApplyGradient(0, color, -1));
                Assert.Throws<ArgumentOutOfRangeException>(() => palette.ApplyGradient(0, color, Palette.MAX_LENGTH));
            });
        }
    }
}
