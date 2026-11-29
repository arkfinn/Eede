using Eede.Domain.ImageEditing;
using Eede.Domain.ImageEditing.History;
using Eede.Domain.Palettes;
using Eede.Domain.SharedKernel;
using NUnit.Framework;
using System;

namespace Eede.Domain.Tests.ImageEditing;

public class DrawingSessionUndoRedoTests
{
    [Test]
    public void UndoRedo_ShouldRestoreFullPicture()
    {
        var initialPixels = new byte[16]; // 2x2
        var initialPicture = Picture.Create(new PictureSize(2, 2), initialPixels);
        var session = new DrawingSession(initialPicture);

        var nextPixels = new byte[16];
        nextPixels[0] = 255; // Change one pixel
        var nextPicture = Picture.Create(new PictureSize(2, 2), nextPixels);

        // Push new state
        var sessionAfterPush = session.Push(nextPicture);
        Assert.That(sessionAfterPush.CurrentPicture.AsSpan()[0], Is.EqualTo(255));
        Assert.That(sessionAfterPush.CanUndo(), Is.True);

        // Undo
        var undoResult = sessionAfterPush.Undo();
        var sessionAfterUndo = undoResult.Session;
        Assert.That(sessionAfterUndo.CurrentPicture.AsSpan()[0], Is.EqualTo(0));
        Assert.That(sessionAfterUndo.CanRedo(), Is.True);

        // Redo
        var redoResult = sessionAfterUndo.Redo();
        var sessionAfterRedo = redoResult.Session;
        Assert.That(sessionAfterRedo.CurrentPicture.AsSpan()[0], Is.EqualTo(255));
    }

    [Test]
    public void UndoRedo_WithPushDiff_ShouldRestorePartialArea()
    {
        // 4x4 の透明な画像 (stride = 16)
        var initialPixels = new byte[64];
        var initialPicture = Picture.Create(new PictureSize(4, 4), initialPixels);
        var session = new DrawingSession(initialPicture);

        // (1, 1) から 2x2 の領域を 128 で塗りつぶす
        var afterPixels = new byte[16];
        for (int i = 0; i < 16; i++) afterPixels[i] = 128;
        var diffArea = new PictureArea(new Position(1, 1), new PictureSize(2, 2));
        var nextPicture = initialPicture.Blend(new Eede.Domain.ImageEditing.Blending.DirectImageBlender(), Picture.Create(diffArea.Size, afterPixels), diffArea.Position);

        // PushDiff を実行
        var sessionAfterPush = session.PushDiff(nextPicture, diffArea);

        // (1, 1) のピクセルが 128 になっていることを確認
        // Position(1, 1) -> index = (1 * 4) + (1 * 16) = 20
        Assert.That(sessionAfterPush.CurrentPicture.AsSpan()[20], Is.EqualTo(128));
        Assert.That(sessionAfterPush.CanUndo(), Is.True);

        // Undo
        var undoResult = sessionAfterPush.Undo();
        var sessionAfterUndo = undoResult.Session;
        Assert.That(sessionAfterUndo.CurrentPicture.AsSpan()[20], Is.EqualTo(0));
        Assert.That(sessionAfterUndo.CanRedo(), Is.True);

        // Redo
        var redoResult = sessionAfterUndo.Redo();
        var sessionAfterRedo = redoResult.Session;
        Assert.That(sessionAfterRedo.CurrentPicture.AsSpan()[20], Is.EqualTo(128));
    }

    [Test]
    public void DefaultMaxUndoCount_ShouldBe200()
    {
        var session = new DrawingSession(Picture.CreateEmpty(new PictureSize(2, 2)));
        Assert.That(session.MaxUndoCount, Is.EqualTo(200));
        Assert.That(session.UndoCount, Is.EqualTo(0));
    }

    [Test]
    public void UndoLimit_ShouldDropOldestItem_WhenExceedingLimit()
    {
        var initialPixels = new byte[16]; // 2x2
        var initialPicture = Picture.Create(new PictureSize(2, 2), initialPixels);
        var session = new DrawingSession(initialPicture, maxUndoCount: 3);

        // 4回変更をPushする (値: 10, 20, 30, 40)
        for (byte i = 1; i <= 4; i++)
        {
            var p = new byte[16];
            p[0] = (byte)(i * 10);
            session = session.Push(Picture.Create(new PictureSize(2, 2), p));
        }

        // 現在値は 40、UndoCount は上限の 3
        Assert.That(session.CurrentPicture.AsSpan()[0], Is.EqualTo(40));
        Assert.That(session.UndoCount, Is.EqualTo(3));

        // 1回目 Undo -> 30
        var u1 = session.Undo();
        Assert.That(u1.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(30));
        Assert.That(u1.Session.UndoCount, Is.EqualTo(2));
        Assert.That(u1.Session.CanUndo(), Is.True);

        // 2回目 Undo -> 20
        var u2 = u1.Session.Undo();
        Assert.That(u2.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(20));
        Assert.That(u2.Session.UndoCount, Is.EqualTo(1));
        Assert.That(u2.Session.CanUndo(), Is.True);

        // 3回目 Undo -> 10
        var u3 = u2.Session.Undo();
        Assert.That(u3.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(10));
        Assert.That(u3.Session.UndoCount, Is.EqualTo(0));

        // 上限 3 なので、最古の初期状態 0 への復元は破棄されており Undo 不可
        Assert.That(u3.Session.CanUndo(), Is.False);
    }

    [Test]
    public void PushDiff_ShouldStoreOnlyBefore_AndSupportMultipleUndoRedoCycles()
    {
        // 4x4 初期画像 (全ピクセル 0)
        var initialPixels = new byte[64];
        var initialPicture = Picture.Create(new PictureSize(4, 4), initialPixels);
        var session = new DrawingSession(initialPicture);

        // 2x2 領域 (1, 1) を 200 に変更
        var p200 = new byte[16];
        for (int i = 0; i < 16; i++) p200[i] = 200;
        var diffArea = new PictureArea(new Position(1, 1), new PictureSize(2, 2));
        var nextPicture = initialPicture.Blend(new Eede.Domain.ImageEditing.Blending.DirectImageBlender(), Picture.Create(diffArea.Size, p200), diffArea.Position);

        var pushedSession = session.PushDiff(nextPicture, diffArea);

        // 1回目の Undo -> 0 に戻る
        var u1 = pushedSession.Undo();
        Assert.That(u1.Session.CurrentPicture.AsSpan()[20], Is.EqualTo(0));
        // Undo結果の Item から、元の DiffHistoryItem の After が null だった（メモリ節約されていた）ことを検証
        var diffItem = u1.Item as Eede.Domain.ImageEditing.History.DiffHistoryItem;
        Assert.That(diffItem, Is.Not.Null);
        Assert.That(diffItem!.Diffs[0].After, Is.Null, "Initial PushDiff should not allocate After picture to save memory");

        // 1回目の Redo -> 200 に復元
        var r1 = u1.Session.Redo();
        Assert.That(r1.Session.CurrentPicture.AsSpan()[20], Is.EqualTo(200));

        // 2回目の Undo -> 再び 0 に戻る
        var u2 = r1.Session.Undo();
        Assert.That(u2.Session.CurrentPicture.AsSpan()[20], Is.EqualTo(0));

        // 2回目の Redo -> 再び 200 に復元
        var r2 = u2.Session.Redo();
        Assert.That(r2.Session.CurrentPicture.AsSpan()[20], Is.EqualTo(200));
    }

    [Test]
    public void PushPaletteUpdate_UndoRedo_ShouldMoveHistoryItemWithoutChangingCanvas()
    {
        var initialPicture = Picture.CreateEmpty(new PictureSize(2, 2));
        var session = new DrawingSession(initialPicture);
        var tabId = Guid.NewGuid();
        var before = Palette.Create();
        var after = before.Apply(0, new ArgbColor(255, 255, 0, 0));

        var pushed = session.PushPaletteUpdate(tabId, before, after);
        Assert.Multiple(() =>
        {
            Assert.That(pushed.CanUndo(), Is.True);
            Assert.That(pushed.CanRedo(), Is.False);
            Assert.That(pushed.CurrentPicture, Is.SameAs(initialPicture));
        });

        var undoResult = pushed.Undo();
        Assert.Multiple(() =>
        {
            Assert.That(undoResult.Item, Is.TypeOf<PaletteHistoryItem>());
            var item = (PaletteHistoryItem)undoResult.Item!;
            Assert.That(item.TabId, Is.EqualTo(tabId));
            Assert.That(item.Before, Is.EqualTo(before));
            Assert.That(item.After, Is.EqualTo(after));
            Assert.That(undoResult.Session.CurrentPicture, Is.SameAs(initialPicture));
            Assert.That(undoResult.Session.CanUndo(), Is.False);
            Assert.That(undoResult.Session.CanRedo(), Is.True);
        });

        var redoResult = undoResult.Session.Redo();
        Assert.Multiple(() =>
        {
            Assert.That(redoResult.Item, Is.TypeOf<PaletteHistoryItem>());
            var item = (PaletteHistoryItem)redoResult.Item!;
            Assert.That(item.TabId, Is.EqualTo(tabId));
            Assert.That(item.Before, Is.EqualTo(before));
            Assert.That(item.After, Is.EqualTo(after));
            Assert.That(redoResult.Session.CurrentPicture, Is.SameAs(initialPicture));
            Assert.That(redoResult.Session.CanUndo(), Is.True);
            Assert.That(redoResult.Session.CanRedo(), Is.False);
        });
    }

    [Test]
    public void PushPaletteUpdate_MixedWithCanvasPush_ShouldUndoAndRedoInChronologicalOrder()
    {
        var p0 = Picture.Create(new PictureSize(2, 2), new byte[16]);
        var p1Bytes = new byte[16];
        p1Bytes[0] = 100;
        var p1 = Picture.Create(new PictureSize(2, 2), p1Bytes);

        var tabId = Guid.NewGuid();
        var pal0 = Palette.Create();
        var pal1 = pal0.Apply(1, new ArgbColor(255, 10, 20, 30));

        var s1 = new DrawingSession(p0).Push(p1);
        var s2 = s1.PushPaletteUpdate(tabId, pal0, pal1);

        // 1回目 Undo -> パレット操作が戻る（画像は p1 のまま）
        var u1 = s2.Undo();
        Assert.Multiple(() =>
        {
            Assert.That(u1.Item, Is.TypeOf<PaletteHistoryItem>());
            Assert.That(u1.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(100));
        });

        // 2回目 Undo -> 画像操作が戻る（画像は p0 へ）
        var u2 = u1.Session.Undo();
        Assert.Multiple(() =>
        {
            Assert.That(u2.Item, Is.TypeOf<CanvasHistoryItem>());
            Assert.That(u2.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(0));
        });

        // 1回目 Redo -> 画像操作がやり直される（画像は p1 へ）
        var r1 = u2.Session.Redo();
        Assert.Multiple(() =>
        {
            Assert.That(r1.Item, Is.TypeOf<CanvasHistoryItem>());
            Assert.That(r1.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(100));
        });

        // 2回目 Redo -> パレット操作がやり直される
        var r2 = r1.Session.Redo();
        Assert.Multiple(() =>
        {
            Assert.That(r2.Item, Is.TypeOf<PaletteHistoryItem>());
            Assert.That(r2.Session.CurrentPicture.AsSpan()[0], Is.EqualTo(100));
        });
    }

    [Test]
    public void PushPaletteUpdate_WhenBeforeEqualsAfter_ShouldReturnSameSessionWithoutPushingHistory()
    {
        var initialPicture = Picture.CreateEmpty(new PictureSize(2, 2));
        var session = new DrawingSession(initialPicture);
        var tabId = Guid.NewGuid();
        var palette = Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3));
        var sameContentPalette = Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3));

        var result = session.PushPaletteUpdate(tabId, palette, sameContentPalette);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(session));
            Assert.That(result.CanUndo(), Is.False);
            Assert.That(result.UndoCount, Is.EqualTo(0));
        });
    }
}
