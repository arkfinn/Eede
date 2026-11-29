#nullable enable
using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media.Imaging;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using Eede.Application.Animations;
using Eede.Application.Infrastructure;
using Eede.Application.Pictures;
using Eede.Domain.Animations;
using Eede.Domain.Files;
using Eede.Domain.ImageEditing;
using Eede.Domain.SharedKernel;
using Eede.Presentation;
using Eede.Presentation.Common.Adapters;
using Eede.Presentation.Settings;
using Eede.Presentation.ViewModels.Animations;
using Eede.Presentation.ViewModels.DataDisplay;
using Eede.Presentation.Views.DataDisplay;
using Moq;
using NUnit.Framework;

namespace Eede.Tests.Presentation.Views.DataDisplay;

[TestFixture]
public class PictureDockLifecycleTests
{
    private static DockPictureViewModel CreateDockVm(string path)
    {
        var patternsMock = new Mock<IAnimationPatternsProvider>();
        patternsMock.Setup(x => x.Current).Returns(new AnimationPatterns());
        var animVm = new AnimationViewModel(
            patternsMock.Object,
            new Mock<IAnimationPatternEditor>().Object,
            new Mock<IFileSystem>().Object,
            new AvaloniaBitmapAdapter());
        var vm = new DockPictureViewModel(
            new GlobalState(),
            animVm,
            new Mock<IBitmapAdapter<Bitmap>>().Object,
            new Mock<IPictureFileIO>().Object);
        vm.Initialize(Picture.CreateEmpty(new PictureSize(8, 8)), new FilePath(path));
        return vm;
    }

    private static (PictureDock Dock, InjectableDockFactory Factory, ObservableCollection<DockPictureViewModel> Pictures) CreateDock()
    {
        var factory = new InjectableDockFactory();
        var pictures = new ObservableCollection<DockPictureViewModel>();
        var dock = new PictureDock
        {
            Factory = factory,
            VisibleDockables = factory.CreateList<IDockable>(),
            DocumentTemplate = new DocumentTemplate { Content = new Border() },
            Pictures = pictures
        };
        return (dock, factory, pictures);
    }

    [AvaloniaTest]
    public void CloseViaPicturesRemove_RemovesPictureDocumentFromVisibleDockables_AndAllowsReopenWithoutDuplicates()
    {
        var (dock, _, pictures) = CreateDock();
        var vm1 = CreateDockVm("C:/test/reopen.png");

        pictures.Add(vm1);
        Assert.That(dock.VisibleDockables!.OfType<PictureDocument>().Count(), Is.EqualTo(1));

        // Ctrl+W (CloseActivePictureCommand) 相当の Pictures.Remove
        pictures.Remove(vm1);

        Assert.Multiple(() =>
        {
            Assert.That(vm1.Enabled, Is.False);
            Assert.That(dock.VisibleDockables!.OfType<PictureDocument>().Count(), Is.EqualTo(0), "Pictures.Remove 時に Dock からも除去されること");
        });

        // 再度同じファイルを開く
        var vm2 = CreateDockVm("C:/test/reopen.png");
        pictures.Add(vm2);

        var docs = dock.VisibleDockables!.OfType<PictureDocument>().ToList();
        Assert.That(docs.Count, Is.EqualTo(1), "再オープン後にゾンビと二重にならないこと");
        Assert.That(docs[0].DataContext, Is.SameAs(vm2));
    }

    [AvaloniaTest]
    public void CloseViaDocumentOnClose_RemovesFromPicturesAndDockWithoutReentrancyError()
    {
        var (dock, factory, pictures) = CreateDock();
        var vm = CreateDockVm("C:/test/close_button.png");
        pictures.Add(vm);

        var doc = dock.VisibleDockables!.OfType<PictureDocument>().Single();
        Assert.DoesNotThrow(() => factory.CloseDockable(doc));

        Assert.Multiple(() =>
        {
            Assert.That(pictures, Is.Empty);
            Assert.That(dock.VisibleDockables!.OfType<PictureDocument>(), Is.Empty);
            Assert.That(vm.Enabled, Is.False);
        });
    }

    [AvaloniaTest]
    public void CloseViaPicturesRemove_UpdatesActiveDockableAndDetachesRequestClose()
    {
        var (dock, factory, pictures) = CreateDock();
        var welcomeDoc = new Document { Title = "ようこそ", CanClose = false };
        dock.VisibleDockables!.Add(welcomeDoc);
        dock.ActiveDockable = welcomeDoc;

        IDockable? lastActiveFromFactory = welcomeDoc;
        factory.ActiveDockableChanged += (_, d) => lastActiveFromFactory = d;

        var vm1 = CreateDockVm("C:/test/doc1.png");
        var vm2 = CreateDockVm("C:/test/doc2.png");
        pictures.Add(vm1);
        pictures.Add(vm2);

        var doc1 = dock.VisibleDockables.OfType<PictureDocument>().Single(d => ReferenceEquals(d.DataContext, vm1));
        var doc2 = dock.VisibleDockables.OfType<PictureDocument>().Single(d => ReferenceEquals(d.DataContext, vm2));
        Assert.That(dock.ActiveDockable, Is.SameAs(doc2));

        // アクティブタブを Pictures.Remove で閉じる
        pictures.Remove(vm2);

        Assert.Multiple(() =>
        {
            Assert.That(dock.VisibleDockables.Contains(doc2), Is.False);
            Assert.That(dock.ActiveDockable, Is.Not.SameAs(doc2), "閉じたドキュメントが ActiveDockable に残らないこと");
            Assert.That(lastActiveFromFactory, Is.Not.SameAs(doc2), "Factory 通知の ActiveDockable も更新されること");
            Assert.That((object?)doc2.CloseAction, Is.Null);
        });

        // 既存タブを ActivateDocument で前面化できること
        Assert.That(dock.ActivateDocument(vm1), Is.True);
        Assert.That(dock.ActiveDockable, Is.SameAs(doc1));
    }

    [AvaloniaTest]
    public async System.Threading.Tasks.Task CloseViaDocumentOnClose_WhenEditedAndCanceled_KeepsDocumentAndAllowsLaterClose()
    {
        var (dock, factory, pictures) = CreateDock();
        var vm = CreateDockVm("C:/test/unsaved.png");
        vm.Edited = true;
        pictures.Add(vm);

        var doc = dock.VisibleDockables!.OfType<PictureDocument>().Single();
        var tcs = new System.Threading.Tasks.TaskCompletionSource<Eede.Presentation.Common.Enums.SaveAlertResult>();
        Eede.Presentation.Views.Pages.MainView.InlineSaveAlertHandler = _ => tcs.Task;

        try
        {
            // キャンセルを選択
            factory.CloseDockable(doc);
            tcs.SetResult(Eede.Presentation.Common.Enums.SaveAlertResult.Cancel);
            await System.Threading.Tasks.Task.Delay(20);

            Assert.Multiple(() =>
            {
                Assert.That(pictures.Count, Is.EqualTo(1), "キャンセル時は Pictures に残ること");
                Assert.That(dock.VisibleDockables!.Contains(doc), Is.True, "キャンセル時は Dock に残ること");
            });

            // 今度は「保存せず閉じる」を選択
            tcs = new System.Threading.Tasks.TaskCompletionSource<Eede.Presentation.Common.Enums.SaveAlertResult>();
            factory.CloseDockable(doc);
            tcs.SetResult(Eede.Presentation.Common.Enums.SaveAlertResult.NoSave);
            await System.Threading.Tasks.Task.Delay(20);

            Assert.Multiple(() =>
            {
                Assert.That(pictures, Is.Empty, "NoSave 選択後は Pictures から除去されること");
                Assert.That(dock.VisibleDockables!.Contains(doc), Is.False, "NoSave 選択後は Dock から除去されること");
            });
        }
        finally
        {
            Eede.Presentation.Views.Pages.MainView.InlineSaveAlertHandler = null;
        }
    }
}
