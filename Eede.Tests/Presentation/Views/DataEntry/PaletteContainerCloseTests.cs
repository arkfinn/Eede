using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Eede.Application.Animations;
using Eede.Application.Drawings;
using Eede.Application.Infrastructure;
using Eede.Application.Pictures;
using Eede.Application.Settings;
using Eede.Application.UseCase.Animations;
using Eede.Application.UseCase.Pictures;
using Eede.Application.UseCase.Settings;
using Eede.Domain.Animations;
using Eede.Domain.ImageEditing;
using Eede.Domain.ImageEditing.DrawingTools;
using Eede.Domain.Palettes;
using Eede.Domain.SharedKernel;
using Eede.Presentation.Common.Adapters;
using Eede.Presentation.Common.Enums;
using Eede.Presentation.Common.Models;
using Eede.Presentation.Coordinators;
using Eede.Presentation.Settings;
using Eede.Presentation.Theming;
using Eede.Presentation.ViewModels.Animations;
using Eede.Presentation.ViewModels.DataDisplay;
using Eede.Presentation.ViewModels.DataEntry;
using Eede.Presentation.ViewModels.General;
using Eede.Presentation.ViewModels.Pages;
using Eede.Presentation.Views.DataEntry;
using Eede.Presentation.Views.Pages;
using Moq;
using NUnit.Framework;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using System.Threading.Tasks;

namespace Eede.Presentation.Tests.Views.DataEntry;

#nullable enable

[TestFixture]
public class PaletteContainerCloseTests
{
    private Mock<IPaletteRepository> _paletteRepositoryMock = default!;
    private Mock<IPaletteSessionRepository> _paletteSessionRepositoryMock = default!;

    [SetUp]
    public void SetUp()
    {
        _paletteRepositoryMock = new Mock<IPaletteRepository>();
        _paletteSessionRepositoryMock = new Mock<IPaletteSessionRepository>();
        _paletteSessionRepositoryMock.Setup(x => x.LoadAsync()).ReturnsAsync(Array.Empty<string>());
    }

    private MainViewModel CreateMainViewModel()
    {
        var state = new GlobalState();
        var clipboard = new Mock<IClipboard>().Object;
        var bitmapAdapter = new AvaloniaBitmapAdapter();
        var pictureRepo = new Mock<IPictureRepository>().Object;
        var drawStyleFactory = new Mock<IDrawStyleFactory>();
        drawStyleFactory.Setup(x => x.Create(It.IsAny<DrawStyleType>())).Returns(new Mock<IDrawStyle>().Object);
        var sessionProvider = new DrawingSessionProvider();
        sessionProvider.Update(new DrawingSession(Picture.CreateEmpty(new PictureSize(16, 16))));
        var coordinator = new InteractionCoordinator(sessionProvider);
        var selectionClipboard = new SelectionClipboard(new CopySelectionUseCase(clipboard), new CutSelectionUseCase(clipboard), new PasteFromClipboardUseCase(clipboard, sessionProvider));
        var drawableCanvasVM = new DrawableCanvasViewModel(state, new Mock<IAddFrameProvider>().Object, clipboard, bitmapAdapter, sessionProvider, selectionClipboard, coordinator);
        var patternsProvider = new AnimationPatternsProvider();
        var animationVM = new AnimationViewModel(patternsProvider, new AnimationPatternEditor(new AddAnimationPatternUseCase(patternsProvider), new ReplaceAnimationPatternUseCase(patternsProvider), new RemoveAnimationPatternUseCase(patternsProvider)), new Mock<IFileSystem>().Object, bitmapAdapter);
        var settingsRepo = new Mock<ISettingsRepository>();
        settingsRepo.Setup(x => x.LoadAsync()).ReturnsAsync(new AppSettings());
        var pictureFileIO = new PictureFileIO(new SavePictureUseCase(pictureRepo, settingsRepo.Object), new LoadPictureUseCase(pictureRepo, settingsRepo.Object));
        var paletteVM = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);

        return new MainViewModel(
            state, clipboard, bitmapAdapter, pictureRepo, drawStyleFactory.Object,
            new Mock<ITransformImageUseCase>().Object, new Mock<IScalingImageUseCase>().Object,
            new Mock<ITransferImageToCanvasUseCase>().Object, new Mock<ITransferImageFromCanvasUseCase>().Object,
            sessionProvider, drawableCanvasVM, animationVM, new DrawingSessionViewModel(sessionProvider),
            paletteVM,
            pictureFileIO, new Mock<IThemeDetector>().Object,
            new LoadSettingsUseCase(settingsRepo.Object), new SaveSettingsUseCase(settingsRepo.Object),
            new WelcomeViewModel(settingsRepo.Object, new Mock<IExternalBrowserLauncher>().Object),
            () => new DockPictureViewModel(state, animationVM, bitmapAdapter, pictureFileIO),
            () => new NewPictureWindowViewModel()
        );
    }

    private static List<Exception> ObserveCommandErrors(PaletteContainerViewModel vm)
    {
        var errors = new List<Exception>();
        vm.CloseTabCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.CloseOthersCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.SaveTabCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.SavePaletteCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.SavePaletteAsCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.LoadPaletteCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        vm.SelectTabCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));
        return errors;
    }

    private static void AssertNoCommandErrors(List<Exception> errors)
    {
        if (errors.Count > 0)
        {
            Assert.Fail("ReactiveCommand.ThrownExceptions fired:" + Environment.NewLine +
                string.Join(Environment.NewLine + "---" + Environment.NewLine, errors.Select(e => e.ToString())));
        }
    }

    [AvaloniaTest]
    public async Task MainView_CloseButton_OnDirtyTab_ShouldConfirmAndCloseWithoutUnhandledError()
    {
        var mainVm = CreateMainViewModel();
        var paletteVm = mainVm.PaletteContainerViewModel;
        var errors = ObserveCommandErrors(paletteVm);

        var mainView = new MainView { DataContext = mainVm };
        var window = new Window { Content = mainView, Width = 1024, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        bool saveAlertOpened = false;
        using var openedSub = Window.WindowOpenedEvent.AddClassHandler<Eede.Views.Pages.SaveAlertWindow>((w, _) =>
        {
            saveAlertOpened = true;
            Dispatcher.UIThread.Post(() => w.NoSaveCommand.Execute(null));
        });

        try
        {
            var paletteContainer = mainView.GetVisualDescendants().OfType<PaletteContainer>().FirstOrDefault();
            Assert.That(paletteContainer, Is.Not.Null);

            paletteVm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 77, 88, 99)), "dirty_imp.png", "src_dirty_imp");
            Dispatcher.UIThread.RunJobs();

            var dirtyTab = paletteVm.Tabs.Last();
            dirtyTab.Palette = dirtyTab.Palette.Apply(2, new ArgbColor(255, 1, 2, 3));
            Dispatcher.UIThread.RunJobs();
            Assert.That(dirtyTab.IsDirty, Is.True);

            var btnDirty = paletteContainer!.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Command == paletteVm.CloseTabCommand && ReferenceEquals(b.CommandParameter, dirtyTab));
            Assert.That(btnDirty, Is.Not.Null);

            var pt = btnDirty!.TranslatePoint(new Point(btnDirty.Bounds.Width / 2, btnDirty.Bounds.Height / 2), window);
            Assert.That(pt, Is.Not.Null);
            window.MouseDown(pt!.Value, MouseButton.Left);
            window.MouseUp(pt.Value, MouseButton.Left);

            for (int i = 0; i < 30 && paletteVm.Tabs.Contains(dirtyTab); i++)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }

            AssertNoCommandErrors(errors);
            Assert.Multiple(() =>
            {
                Assert.That(saveAlertOpened, Is.True, "MainView 配下の PaletteContainer でも保存確認ダイアログが開くこと");
                Assert.That(paletteVm.Tabs.Contains(dirtyTab), Is.False, "保存しない選択後にタブが閉じられること");
                Assert.That(paletteContainer.ViewModel, Is.SameAs(paletteVm), "ReactiveUserControl.ViewModel が DataContext と同期していること");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public async Task MainView_ContextMenu_CloseAndCloseOthers_OnDirtyAndCleanTabs_ShouldWorkWithoutErrors()
    {
        var mainVm = CreateMainViewModel();
        var paletteVm = mainVm.PaletteContainerViewModel;
        var errors = ObserveCommandErrors(paletteVm);

        var mainView = new MainView { DataContext = mainVm };
        var window = new Window { Content = mainView, Width = 1024, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        using var openedSub = Window.WindowOpenedEvent.AddClassHandler<Eede.Views.Pages.SaveAlertWindow>((w, _) =>
        {
            Dispatcher.UIThread.Post(() => w.NoSaveCommand.Execute(null));
        });

        try
        {
            var paletteContainer = mainView.GetVisualDescendants().OfType<PaletteContainer>().First();

            paletteVm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 10, 0, 0)), "dirty_a.png", "src_a");
            var tabA = paletteVm.Tabs.Last();
            tabA.Palette = tabA.Palette.Apply(1, new ArgbColor(255, 11, 22, 33));

            paletteVm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 0, 10, 0)), "clean_b.png", "src_b");
            var tabB = paletteVm.Tabs.Last();

            paletteVm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 0, 0, 10)), "keep_c.png", "src_c");
            var tabC = paletteVm.Tabs.Last();
            Dispatcher.UIThread.RunJobs();

            var headerC = paletteContainer.GetVisualDescendants().OfType<StackPanel>()
                .FirstOrDefault(sp => ReferenceEquals(sp.DataContext, tabC) && sp.ContextMenu != null);
            Assert.That(headerC, Is.Not.Null);

            headerC!.ContextMenu!.Open(headerC);
            Dispatcher.UIThread.RunJobs();

            var closeOthersMi = headerC.ContextMenu.Items.OfType<MenuItem>()
                .FirstOrDefault(m => (string?)m.Header == "これ以外をすべて閉じる");
            Assert.That(closeOthersMi?.Command, Is.Not.Null);

            closeOthersMi!.Command!.Execute(closeOthersMi.CommandParameter);
            for (int i = 0; i < 30 && (paletteVm.Tabs.Contains(tabA) || paletteVm.Tabs.Contains(tabB)); i++)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }

            AssertNoCommandErrors(errors);
            Assert.Multiple(() =>
            {
                Assert.That(paletteVm.Tabs.Contains(tabA), Is.False, "編集済み他タブも確認後に閉じられること");
                Assert.That(paletteVm.Tabs.Contains(tabB), Is.False, "未編集他タブも閉じられること");
                Assert.That(paletteVm.Tabs.Contains(tabC), Is.True, "対象タブは残ること");
                Assert.That(paletteVm.Tabs.Any(t => !t.IsClosable), Is.True, "閉じられない初期一時タブは残ること");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public async Task Commands_WithNullParameter_ShouldNotThrowOrEmitCommandError()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);

        await vm.CloseTabCommand.Execute(null!).ToTask();
        await vm.CloseOthersCommand.Execute(null!).ToTask();
        await vm.SaveTabCommand.Execute(null!).ToTask();
        await vm.SelectTabCommand.Execute(null!).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.That(vm.Tabs.Count, Is.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task CloseTabCommand_OnDirtyFileTab_WhenSaveThrowsIOException_ShouldKeepTabAndDirtyWithoutCommandError()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        var filePath = @"C:\readonly.aact";
        var palette = Palette.Create().Apply(0, new ArgbColor(255, 10, 20, 30));
        _paletteRepositoryMock.Setup(x => x.Find(filePath)).Returns(palette);
        _paletteRepositoryMock.Setup(x => x.Save(It.IsAny<Palette>(), filePath))
            .Throws(new IOException("Access denied"));

        vm.LoadPalette(filePath);
        var tab = vm.Tabs[0];
        tab.Palette = tab.Palette.Apply(1, new ArgbColor(255, 255, 0, 0));
        Assert.That(tab.IsDirty, Is.True);

        vm.ConfirmCloseInteraction.RegisterHandler(ctx => ctx.SetOutput(SaveAlertResult.Save));

        await vm.CloseTabCommand.Execute(tab).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.Multiple(() =>
        {
            Assert.That(vm.Tabs.Contains(tab), Is.True, "保存失敗時はタブが閉じられないこと");
            Assert.That(tab.IsDirty, Is.True, "保存失敗時は Dirty 状態が維持されること");
        });
    }

    [AvaloniaTest]
    public async Task SaveTabCommand_AndSavePaletteAs_WhenRepositoryThrowsNotSupportedException_ShouldNotEmitCommandError()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        var filePath = @"C:\bad.unsupported";
        var palette = Palette.Create().Apply(0, new ArgbColor(255, 10, 20, 30));
        _paletteRepositoryMock.Setup(x => x.Find(filePath)).Returns(palette);
        _paletteRepositoryMock.Setup(x => x.Save(It.IsAny<Palette>(), It.IsAny<string>()))
            .Throws(new NotSupportedException("Unsupported extension"));

        vm.LoadPalette(filePath);
        var tab = vm.Tabs[0];
        tab.Palette = tab.Palette.Apply(1, new ArgbColor(255, 255, 0, 0));

        await vm.SaveTabCommand.Execute(tab).ToTask();
        await vm.SavePaletteCommand.Execute(null).ToTask();

        var storageMock = new Mock<IFileStorage>();
        storageMock.Setup(x => x.SavePaletteFilePickerAsync()).ReturnsAsync(new Uri(filePath));
        await vm.SavePaletteAsCommand.Execute(storageMock.Object).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.That(tab.IsDirty, Is.True, "保存失敗時は Dirty 状態が維持されること");
    }

    [AvaloniaTest]
    public async Task CloseTabCommand_OnDirtyImportedTab_WhenSaveSelected_ShouldUseViewModelFileStorage()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        var storageMock = new Mock<IFileStorage>();
        var savedPath = @"C:\saved_import.aact";
        storageMock.Setup(x => x.SavePaletteFilePickerAsync()).ReturnsAsync(new Uri(savedPath));
        vm.FileStorage = storageMock.Object;

        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3)), "import.png", "src_import");
        var tab = vm.Tabs[1];
        tab.Palette = tab.Palette.Apply(1, new ArgbColor(255, 4, 5, 6));
        vm.ConfirmCloseInteraction.RegisterHandler(ctx => ctx.SetOutput(SaveAlertResult.Save));

        await vm.CloseTabCommand.Execute(tab).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        _paletteRepositoryMock.Verify(x => x.Save(tab.Palette, savedPath), Times.Once);
        Assert.That(vm.Tabs.Contains(tab), Is.False, "保存成功後にタブが閉じられること");
    }

    [AvaloniaTest]
    public async Task PaletteContainer_WhenDetachedAndReattached_ShouldCleanupOldHandlerAndRebind()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3)), "reattach.png", "src_reattach");
        var tab = vm.Tabs[1];
        tab.Palette = tab.Palette.Apply(1, new ArgbColor(255, 4, 5, 6));

        var view = new PaletteContainer { DataContext = vm };
        var window1 = new Window { Content = view, Width = 800, Height = 400 };
        window1.Show();
        Dispatcher.UIThread.RunJobs();

        // window1 からデタッチ（旧ハンドラは解除されるべき）
        window1.Content = null;
        window1.Close();
        Dispatcher.UIThread.RunJobs();

        // デタッチ中は旧 view のハンドラが残っていないことを確認（別ハンドラを登録せずに CloseTab してもデタッチ済み view の DoConfirmCloseAsync が呼ばれない）
        bool inlineCalledWhileDetached = false;
        var prevHandler = MainView.InlineSaveAlertHandler;
        MainView.InlineSaveAlertHandler = _ =>
        {
            inlineCalledWhileDetached = true;
            return Task.FromResult(SaveAlertResult.Cancel);
        };

        // window2 に再アタッチし、今度は SaveAlertWindow が開くことを確認
        var window2 = new Window { Content = view, Width = 800, Height = 400 };
        window2.Show();
        Dispatcher.UIThread.RunJobs();

        int alertCount = 0;
        using var openedSub = Window.WindowOpenedEvent.AddClassHandler<Eede.Views.Pages.SaveAlertWindow>((w, _) =>
        {
            alertCount++;
            Dispatcher.UIThread.Post(() => w.NoSaveCommand.Execute(null));
        });

        try
        {
            await vm.CloseTabCommand.Execute(tab).ToTask();
            Dispatcher.UIThread.RunJobs();

            AssertNoCommandErrors(errors);
            Assert.Multiple(() =>
            {
                Assert.That(inlineCalledWhileDetached, Is.False);
                Assert.That(alertCount, Is.EqualTo(1), "再アタッチ後のハンドラが1回だけ呼ばれること");
                Assert.That(vm.Tabs.Contains(tab), Is.False);
            });
        }
        finally
        {
            MainView.InlineSaveAlertHandler = prevHandler;
            window2.Close();
        }
    }

    [AvaloniaTest]
    public async Task CloseOthersCommand_WithUnclosableInitialTab_ShouldStillCloseOtherClosableTabs()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 10, 0, 0)), "first.png", "src_1");
        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 0, 10, 0)), "second.png", "src_2");

        var tempTab = vm.Tabs[0];
        var firstTab = vm.Tabs[1];
        var secondTab = vm.Tabs[2];

        await vm.CloseOthersCommand.Execute(secondTab).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.Multiple(() =>
        {
            Assert.That(vm.Tabs.Contains(tempTab), Is.True, "閉じられない初期一時タブは残ること");
            Assert.That(vm.Tabs.Contains(firstTab), Is.False, "閉じられる他のタブは閉じられること");
            Assert.That(vm.Tabs.Contains(secondTab), Is.True, "指定タブは残ること");
        });
    }

    [AvaloniaTest]
    public async Task CloseTabCommand_RapidDoubleExecution_ShouldCloseOnceWithoutError()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);
        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 10, 20, 30)), "double.png", "src_double");
        var tab = vm.Tabs[1];

        await vm.CloseTabCommand.Execute(tab).ToTask();
        await vm.CloseTabCommand.Execute(tab).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.That(vm.Tabs.Contains(tab), Is.False);
        Assert.That(vm.Tabs.Count, Is.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task CloseButton_OnOnlyFileTab_ShouldAutoCreateTemporaryTabWithoutError()
    {
        var mainVm = CreateMainViewModel();
        var paletteVm = mainVm.PaletteContainerViewModel;
        var errors = ObserveCommandErrors(paletteVm);

        var filePath = @"C:\only.aact";
        _paletteRepositoryMock.Setup(x => x.Find(filePath)).Returns(Palette.Create().Apply(0, new ArgbColor(255, 50, 60, 70)));
        paletteVm.LoadPalette(filePath);
        var onlyTab = paletteVm.Tabs[0];

        var mainView = new MainView { DataContext = mainVm };
        var window = new Window { Content = mainView, Width = 1024, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            var paletteContainer = mainView.GetVisualDescendants().OfType<PaletteContainer>().First();
            var closeBtn = paletteContainer.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.Command == paletteVm.CloseTabCommand && ReferenceEquals(b.CommandParameter, onlyTab));
            Assert.That(closeBtn, Is.Not.Null);

            var pt = closeBtn!.TranslatePoint(new Point(closeBtn.Bounds.Width / 2, closeBtn.Bounds.Height / 2), window);
            window.MouseDown(pt!.Value, MouseButton.Left);
            window.MouseUp(pt.Value, MouseButton.Left);
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();

            AssertNoCommandErrors(errors);
            Assert.Multiple(() =>
            {
                Assert.That(paletteVm.Tabs.Count, Is.EqualTo(1));
                Assert.That(paletteVm.Tabs[0].FilePath, Is.Null);
                Assert.That(paletteVm.Tabs[0].IsClosable, Is.False);
                Assert.That(paletteVm.SelectedTab, Is.SameAs(paletteVm.Tabs[0]));
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public async Task CloseOthersCommand_WhenUserCancelsMidway_ShouldAbortRemainingTabs()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);

        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 10, 0, 0)), "dirty1.png", "src_d1");
        var dirty1 = vm.Tabs.Last();
        dirty1.Palette = dirty1.Palette.Apply(1, new ArgbColor(255, 1, 1, 1));

        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 0, 10, 0)), "clean2.png", "src_c2");
        var clean2 = vm.Tabs.Last();

        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 0, 0, 10)), "keep.png", "src_keep");
        var keep = vm.Tabs.Last();

        vm.ConfirmCloseInteraction.RegisterHandler(ctx => ctx.SetOutput(SaveAlertResult.Cancel));

        await vm.CloseOthersCommand.Execute(keep).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.Multiple(() =>
        {
            Assert.That(vm.Tabs.Contains(dirty1), Is.True, "キャンセルしたタブは残ること");
            Assert.That(vm.Tabs.Contains(clean2), Is.True, "キャンセル時点で後続タブのクローズは中断されること");
            Assert.That(vm.Tabs.Contains(keep), Is.True);
        });
    }

    [AvaloniaTest]
    public async Task CloseTabCommand_OnDirtyTab_WithNoRegisteredInteractionHandler_ShouldKeepTabAndNotThrow()
    {
        var vm = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors = ObserveCommandErrors(vm);

        vm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3)), "orphan.png", "src_orphan");
        var dirtyTab = vm.Tabs[1];
        dirtyTab.Palette = dirtyTab.Palette.Apply(1, new ArgbColor(255, 9, 9, 9));

        await vm.CloseTabCommand.Execute(dirtyTab).ToTask();
        Dispatcher.UIThread.RunJobs();

        AssertNoCommandErrors(errors);
        Assert.That(vm.Tabs.Contains(dirtyTab), Is.True, "ハンドラ未登録時は未保存タブを失わないよう保持すること");
    }

    [AvaloniaTest]
    public async Task PaletteContainer_WhenDataContextSwitched_ShouldDisposePreviousViewModelHandler()
    {
        var vm1 = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var vm2 = new PaletteContainerViewModel(_paletteRepositoryMock.Object, _paletteSessionRepositoryMock.Object);
        var errors1 = ObserveCommandErrors(vm1);

        vm1.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 1, 2, 3)), "old.png", "src_old");
        var dirtyOldTab = vm1.Tabs[1];
        dirtyOldTab.Palette = dirtyOldTab.Palette.Apply(1, new ArgbColor(255, 4, 5, 6));

        var view = new PaletteContainer { DataContext = vm1 };
        view.DataContext = vm2;

        bool inlineCalled = false;
        var prevHandler = MainView.InlineSaveAlertHandler;
        MainView.InlineSaveAlertHandler = _ =>
        {
            inlineCalled = true;
            return Task.FromResult(SaveAlertResult.NoSave);
        };
        try
        {
            await vm1.CloseTabCommand.Execute(dirtyOldTab).ToTask();
            Dispatcher.UIThread.RunJobs();

            AssertNoCommandErrors(errors1);
            Assert.Multiple(() =>
            {
                Assert.That(inlineCalled, Is.False, "DataContext 切替後は旧 ViewModel へのハンドラが解除されていること");
                Assert.That(vm1.Tabs.Contains(dirtyOldTab), Is.True);
            });
        }
        finally
        {
            MainView.InlineSaveAlertHandler = prevHandler;
        }
    }

    [AvaloniaTest]
    [TestCase(SaveAlertResult.Cancel, false)]
    [TestCase(SaveAlertResult.NoSave, true)]
    public async Task MainView_WindowClosing_WithDirtyPaletteTab_ShouldConfirmAndHandleResultWithoutError(SaveAlertResult choice, bool expectClosed)
    {
        var mainVm = CreateMainViewModel();
        var paletteVm = mainVm.PaletteContainerViewModel;
        var errors = ObserveCommandErrors(paletteVm);
        mainVm.RequestCloseCommand.ThrownExceptions.Subscribe(ex => errors.Add(ex));

        var mainView = new MainView { DataContext = mainVm };
        var window = new Window { Content = mainView, Width = 1024, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        bool alertShown = false;
        using var openedSub = Window.WindowOpenedEvent.AddClassHandler<Eede.Views.Pages.SaveAlertWindow>((w, _) =>
        {
            alertShown = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (choice == SaveAlertResult.Cancel) w.CancelCommand.Execute(null);
                else w.NoSaveCommand.Execute(null);
            });
        });

        try
        {
            paletteVm.OpenImportedPalette(Palette.Create().Apply(0, new ArgbColor(255, 80, 90, 100)), "winclose.png", "src_wc");
            var dirtyTab = paletteVm.Tabs.Last();
            dirtyTab.Palette = dirtyTab.Palette.Apply(1, new ArgbColor(255, 1, 2, 3));
            Dispatcher.UIThread.RunJobs();

            window.Close();

            for (int i = 0; i < 30 && (!alertShown || (expectClosed && !mainVm.IsCloseConfirmed)); i++)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }

            AssertNoCommandErrors(errors);
            Assert.Multiple(() =>
            {
                Assert.That(alertShown, Is.True, "ウィンドウ終了時に未保存パレットの保存確認が表示されること");
                Assert.That(mainVm.IsCloseConfirmed, Is.EqualTo(expectClosed));
                Assert.That(paletteVm.Tabs.Contains(dirtyTab), Is.EqualTo(!expectClosed));
            });
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
        }
    }
}
