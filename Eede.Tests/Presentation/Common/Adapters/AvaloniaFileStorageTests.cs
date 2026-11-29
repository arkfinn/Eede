using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Eede.Presentation.Common.Adapters;
using Moq;
using NUnit.Framework;

namespace Eede.Tests.Presentation.Common.Adapters
{
    [TestFixture]
    public class AvaloniaFileStorageTests
    {
        [Test]
        public async Task CacheFile_DoesNotThrow_WhenFileUriIsNotLocalFile()
        {
            var storageFileMock = new Mock<IStorageFile>();
            var blobUri = new Uri("blob:http://localhost:5000/550e8400-e29b-41d4-a716-446655440000");

            storageFileMock.Setup(x => x.Path).Returns(blobUri);
            storageFileMock.Setup(x => x.Name).Returns("dot_art.png");
            storageFileMock.Setup(x => x.OpenReadAsync()).ReturnsAsync(new MemoryStream([0x89, 0x50]));

            // LocalPath アクセスによる InvalidOperationException が発生しないこと
            Assert.DoesNotThrow(() => AvaloniaFileStorage.CacheFile(storageFileMock.Object));

            // URI 文字列でもファイル名でもキャッシュからストリームを取得できること
            await using var streamByUri = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(blobUri.ToString());
            Assert.That(streamByUri, Is.Not.Null);

            await using var streamByName = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync("dot_art.png");
            Assert.That(streamByName, Is.Not.Null);
        }

        [Test]
        public async Task TryOpenStreamStaticAsync_WhenPathIsRooted_DoesNotFallbackToCachedBasenameFromAnotherDirectory()
        {
            var dirAPath = Path.Combine(Path.GetTempPath(), "dirA", "collision_test.png");
            var dirBPath = Path.Combine(Path.GetTempPath(), "dirB", "collision_test.png");

            var storageFileMock = new Mock<IStorageFile>();
            storageFileMock.Setup(x => x.Path).Returns(new Uri(dirAPath));
            storageFileMock.Setup(x => x.Name).Returns("collision_test.png");
            storageFileMock.Setup(x => x.OpenReadAsync()).ReturnsAsync(() => new MemoryStream([0x01, 0x02]));
            storageFileMock.Setup(x => x.OpenWriteAsync()).ReturnsAsync(() => new MemoryStream());

            AvaloniaFileStorage.CacheFile(storageFileMock.Object);

            // 同一のルートパスでは取得可能
            await using var readDirA = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirAPath);
            Assert.That(readDirA, Is.Not.Null);

            // 別ディレクトリのルートパスでは同名ファイルのキャッシュにフォールバックしないこと
            await using var readDirB = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirBPath);
            Assert.That(readDirB, Is.Null);

            await using var writeDirB = await AvaloniaFileStorage.TryOpenWriteStreamStaticAsync(dirBPath);
            Assert.That(writeDirB, Is.Null);
        }

        [Test]
        public async Task CacheFile_InvalidatesStaleDataCache_ForSamePath_WithoutAffectingOtherDirectory()
        {
            var unique = Guid.NewGuid().ToString("N");
            var dirAPath = Path.Combine(Path.GetTempPath(), $"dirA_{unique}", "same.png");
            var dirBPath = Path.Combine(Path.GetTempPath(), $"dirB_{unique}", "same.png");

            var fileA1 = new Mock<IStorageFile>();
            fileA1.Setup(x => x.Path).Returns(new Uri(dirAPath));
            fileA1.Setup(x => x.Name).Returns("same.png");
            fileA1.Setup(x => x.OpenReadAsync()).ReturnsAsync(() => new MemoryStream([0x01, 0x02]));

            var fileB = new Mock<IStorageFile>();
            fileB.Setup(x => x.Path).Returns(new Uri(dirBPath));
            fileB.Setup(x => x.Name).Returns("same.png");
            fileB.Setup(x => x.OpenReadAsync()).ReturnsAsync(() => new MemoryStream([0x09, 0x08]));

            AvaloniaFileStorage.CacheFile(fileA1.Object);
            await using (var s = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirAPath))
            {
                Assert.That(s, Is.Not.Null);
            }

            AvaloniaFileStorage.CacheFile(fileB.Object);
            await using (var s = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirBPath))
            {
                Assert.That(s, Is.Not.Null);
            }

            // dirA のみ内容更新した新しい IStorageFile で再キャッシュ
            var fileA2 = new Mock<IStorageFile>();
            fileA2.Setup(x => x.Path).Returns(new Uri(dirAPath));
            fileA2.Setup(x => x.Name).Returns("same.png");
            fileA2.Setup(x => x.OpenReadAsync()).ReturnsAsync(() => new MemoryStream([0xAA, 0xBB]));
            AvaloniaFileStorage.CacheFile(fileA2.Object);

            await using var readA = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirAPath);
            Assert.That(readA, Is.Not.Null);
            using var msA = new MemoryStream();
            await readA!.CopyToAsync(msA);
            Assert.That(msA.ToArray(), Is.EqualTo(new byte[] { 0xAA, 0xBB }));

            await using var readB = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirBPath);
            Assert.That(readB, Is.Not.Null);
            using var msB = new MemoryStream();
            await readB!.CopyToAsync(msB);
            Assert.That(msB.ToArray(), Is.EqualTo(new byte[] { 0x09, 0x08 }));

            // 空バイトでの UpdateCacheDataIfCached は既存キャッシュを汚染しないこと
            AvaloniaFileStorage.UpdateCacheDataIfCached(dirBPath, Array.Empty<byte>());
            await using var readBAfterEmptyUpdate = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirBPath);
            Assert.That(readBAfterEmptyUpdate, Is.Not.Null);
            using var msBAfterEmpty = new MemoryStream();
            await readBAfterEmptyUpdate!.CopyToAsync(msBAfterEmpty);
            Assert.That(msBAfterEmpty.ToArray(), Is.EqualTo(new byte[] { 0x09, 0x08 }));

            // InvalidateCache(dirA) で dirA のみ破棄され、dirB は影響を受けないこと
            AvaloniaFileStorage.InvalidateCache(dirAPath);
            Assert.That(await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirAPath), Is.Null);
            await using var readBAfterInvalidate = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(dirBPath);
            Assert.That(readBAfterInvalidate, Is.Not.Null);
            AvaloniaFileStorage.InvalidateCache(dirBPath);
        }
    }
}