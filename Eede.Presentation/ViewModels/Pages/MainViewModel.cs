using Eede.Domain.ImageEditing.Filters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Dock.Model.Core;
using Eede.Application.Pictures;
using Eede.Application.UseCase.Pictures;
using Eede.Domain.Files;
using Eede.Domain.ImageEditing;
using Eede.Domain.ImageEditing.Blending;
using Eede.Domain.ImageEditing.DrawingTools;
using Eede.Domain.ImageEditing.GeometricTransformations;
using Eede.Domain.ImageEditing.History;
using Eede.Domain.ImageEditing.Transformation;
using Eede.Domain.Palettes;
using Eede.Application.Palettes;
using Eede.Domain.SharedKernel;
using Eede.Presentation.Actions;
using Eede.Presentation.Common;
using Eede.Presentation.Common.Adapters;
using Eede.Presentation.Common.Models;
using Eede.Application.Infrastructure;
using Eede.Presentation.Events;
using Eede.Presentation.Files;
using Eede.Presentation.Coordinators;
using Eede.Presentation.Theming;
using Eede.Presentation.Settings;
using Eede.Presentation.ViewModels.DataDisplay;
using Eede.Presentation.ViewModels.DataEntry;
using Eede.Presentation.ViewModels.Animations;
using Eede.Presentation.ViewModels.General;
using Eede.Application.Animations;
using Eede.Application.Drawings;
using Eede.Application.Recovery;
using Eede.Application.Settings;
using Eede.Application.UseCase.Settings;
using Eede.Application.UseCase.Updates;
using Eede.Domain.ImageEditing.Recovery;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using RxVoid = ReactiveUI.Primitives.RxVoid;
using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using System.Threading.Tasks;
using ReactiveUI.SourceGenerators;

namespace Eede.Presentation.ViewModels.Pages;

#nullable enable

public partial class MainViewModel : ViewModelBase
{
    public ObservableCollection<DockPictureViewModel> Pictures { get; } = [];
    public DrawableCanvasViewModel DrawableCanvasViewModel { get; }
    public AnimationViewModel AnimationViewModel { get; }

    [Reactive] public partial bool IsRecoveryPromptVisible { get; set; }
    [Reactive] public partial string RecoveryPromptMessage { get; set; }
    public ReactiveCommand<RxVoid, RxVoid> RestoreRecoveryCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> DiscardRecoveryCommand { get; }

    [Reactive] public partial BackgroundColor CurrentBackgroundColor { get; set; }

    public Magnification Magnification
    {
        get => DrawableCanvasViewModel.Magnification;
        set => DrawableCanvasViewModel.Magnification = value;
    }

    [Reactive] public partial DrawStyleType DrawStyle { get; set; }

    [Reactive] public partial IImageBlender ImageBlender { get; set; }
    [Reactive] public partial IImageTransfer ImageTransfer { get; set; }

    [Reactive] public partial ArgbColor PenColor { get; set; }
    [Reactive] public partial Color NowPenColor { get; set; }
    [Reactive] public partial Color SampleColor { get; set; }

    public int PenWidth
    {
        get => DrawableCanvasViewModel.PenSize;
        set => DrawableCanvasViewModel.PenSize = value;
    }

    [Reactive] public partial IImageBlender PullBlender { get; set; }
    [Reactive] public partial IDockable? ActiveDockable { get; set; }
    public event EventHandler<DockPictureViewModel>? PictureActivationRequested;
    private readonly HashSet<string> _openingPaths = new(StringComparer.OrdinalIgnoreCase);

    [Reactive] public partial ObservableCollection<int> MinCursorSizeList { get; set; }
    [Reactive] public partial int MinCursorWidth { get; set; }
    [Reactive] public partial int MinCursorHeight { get; set; }
    [Reactive] public partial PictureSize CursorSize { get; set; }

    [Reactive] public partial DrawingSessionViewModel DrawingSessionViewModel { get; set; }
    [Reactive] public partial IFileStorage? FileStorage { get; set; }
    [Reactive] public partial Cursor? AnimationCursor { get; set; }
    [Reactive] public partial bool IsAnimationPanelExpanded { get; set; }
    [Reactive] public partial bool HasClipboardPicture { get; set; }
    [Reactive] public partial bool IsTransparencyEnabled { get; set; }
    [Reactive] public partial bool IsShowPixelGrid { get; set; }
    [Reactive] public partial bool IsShowCursorGrid { get; set; }

    [Reactive] public partial int SelectedThemeIndex { get; set; }

    [Reactive] public partial bool IsCompactLayout { get; set; }
    [Reactive] public partial bool IsCompactDockActive { get; set; }
    [Reactive] public partial bool IsCompactPaletteOpen { get; set; }
    [Reactive] public partial bool IsCompactToolPanelOpen { get; set; }
    [Reactive] public partial TouchCanvasMode TouchCanvasMode { get; set; }
    [Reactive] public partial TouchDockMode TouchDockMode { get; set; }
    [Reactive] public partial bool IsTouchPaletteRegisterMode { get; set; }

    public bool IsTouchCanvasDrawMode { get => TouchCanvasMode == TouchCanvasMode.Draw; set { if (value) TouchCanvasMode = TouchCanvasMode.Draw; this.RaisePropertyChanged(); } }
    public bool IsTouchCanvasEyedropperMode { get => TouchCanvasMode == TouchCanvasMode.Eyedropper; set { if (value) TouchCanvasMode = TouchCanvasMode.Eyedropper; this.RaisePropertyChanged(); } }
    public bool IsTouchCanvasPanMode { get => TouchCanvasMode == TouchCanvasMode.Pan; set { if (value) TouchCanvasMode = TouchCanvasMode.Pan; this.RaisePropertyChanged(); } }
    public bool IsTouchDockPullMode { get => TouchDockMode == TouchDockMode.Pull; set { if (value) TouchDockMode = TouchDockMode.Pull; this.RaisePropertyChanged(); } }
    public bool IsTouchDockPushMode { get => TouchDockMode == TouchDockMode.Push; set { if (value) TouchDockMode = TouchDockMode.Push; this.RaisePropertyChanged(); } }
    public bool IsTouchDockPanMode { get => TouchDockMode == TouchDockMode.Pan; set { if (value) TouchDockMode = TouchDockMode.Pan; this.RaisePropertyChanged(); } }

    public ReactiveCommand<TouchCanvasMode, RxVoid> SetTouchCanvasModeCommand { get; private set; }
    public ReactiveCommand<TouchDockMode, RxVoid> SetTouchDockModeCommand { get; private set; }

    public bool IsBrowserPlatform => OperatingSystem.IsBrowser();
    public bool IsDesktopPlatform => !OperatingSystem.IsBrowser();

    public WelcomeViewModel WelcomeViewModel { get; }

    [ObservableAsProperty] private bool _isUpdateReady;
    public ReactiveCommand<RxVoid, RxVoid> ApplyUpdateCommand { get; private set; }

    public ReactiveCommand<RxVoid, RxVoid> UndoCommand => DrawingSessionViewModel.UndoCommand;
    public ReactiveCommand<RxVoid, RxVoid> RedoCommand => DrawingSessionViewModel.RedoCommand;
    public ReactiveCommand<IFileStorage?, RxVoid> LoadPictureCommand { get; private set; }
    public ReactiveCommand<IFileStorage?, RxVoid> SavePictureCommand { get; private set; }
    public ReactiveCommand<IFileStorage?, RxVoid> SavePictureAsCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> DeselectCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> SwapColorsCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ResetDefaultColorsCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> IncreasePenWidthCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> DecreasePenWidthCommand { get; private set; }
    public ReactiveCommand<int, RxVoid> SetPenWidthCommand { get; private set; }
    public ReactiveCommand<DrawStyleType, RxVoid> SetDrawStyleCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> TogglePixelGridCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ToggleCursorGridCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ToggleTransparencyCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ZoomInCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ZoomOutCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ResetZoomCommand { get; private set; }
    public ReactiveCommand<float, RxVoid> SetMagnificationCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> CloseActivePictureCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> ToggleAnimationPanelCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> SetLayerStyleRgbCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> SetLayerStyleAlphaCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> SetLayerStyleArgbCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> IncreaseMinCursorSizeCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> DecreaseMinCursorSizeCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> PushToActiveDockCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> PullFromActiveDockCommand { get; private set; }
    public ReactiveCommand<PictureActions, RxVoid> PictureActionCommand { get; private set; }
    public ReactiveCommand<int, RxVoid> PutPaletteColorCommand { get; private set; }
    public ReactiveCommand<int, RxVoid> GetPaletteColorCommand { get; private set; }

    public Interaction<NewPictureWindowViewModel, NewPictureWindowViewModel> ShowCreateNewPictureModal { get; private set; } = new();
    public ReactiveCommand<RxVoid, RxVoid> CreateNewPictureCommand { get; private set; }

    public ReactiveCommand<IFileStorage, RxVoid> LoadPaletteCommand { get; private set; }
    public ReactiveCommand<IFileStorage, RxVoid> SavePaletteCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> PutBackgroundColorCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> GetBackgroundColorCommand { get; private set; }
    public PaletteContainerViewModel PaletteContainerViewModel { get; private set; }

    public const int MaxColorHistory = 16;
    public IReadOnlyList<TilePattern> TilePatterns { get; } =
    [
        TilePattern.Solid,
        TilePattern.Dense87,
        TilePattern.Dense75,
        TilePattern.Dense62,
        TilePattern.Checker50,
        TilePattern.Sparse37,
        TilePattern.Sparse25,
        TilePattern.Sparse12,
    ];
    [Reactive] public partial TilePattern SelectedTilePattern { get; set; }
    [Reactive] public partial bool IsTilePatternShiftedX { get; set; }
    public ObservableCollection<ArgbColor> ColorHistory { get; } = [];
    public ReactiveCommand<TilePattern, RxVoid> SelectTilePatternCommand { get; private set; }
    public ReactiveCommand<ArgbColor, RxVoid> SelectHistoryColorCommand { get; private set; }

    public Interaction<ScalingDialogViewModel, ResizeContext?> ShowScalingModal { get; private set; } = new();
    public ReactiveCommand<RxVoid, RxVoid> ScalingCommand { get; private set; }

    // Viewにウィンドウを閉じるよう通知するためのInteraction
    public Interaction<Unit, Unit> CloseWindowInteraction { get; private set; } = new();

    // Viewからのクローズ要求を受け取るためのコマンド
    public ReactiveCommand<RxVoid, RxVoid> RequestCloseCommand { get; private set; }

    private bool _isCloseConfirmed;
    public bool IsCloseConfirmed
    {
        get => _isCloseConfirmed;
        private set => this.RaiseAndSetIfChanged(ref _isCloseConfirmed, value);
    }

    private readonly IBitmapAdapter<Avalonia.Media.Imaging.Bitmap> _bitmapAdapter;
    private readonly IPictureRepository _pictureRepository;
    private readonly IDrawStyleFactory _drawStyleFactory;
    private readonly ITransformImageUseCase _transformImageUseCase;
    private readonly IScalingImageUseCase _scalingImageUseCase;
    private readonly ITransferImageToCanvasUseCase _transferImageToCanvasUseCase;
    private readonly ITransferImageFromCanvasUseCase _transferImageFromCanvasUseCase;
    private readonly IDrawingSessionProvider _drawingSessionProvider;
    private readonly IPictureFileIO _pictureFileIO;
    private readonly IThemeDetector _themeDetector;
    private readonly ILoadSettingsUseCase _loadSettingsUseCase;
    private readonly ISaveSettingsUseCase _saveSettingsUseCase;
    private readonly IAppUpdater? _appUpdater;
    private readonly CheckUpdateUseCase? _checkUpdateUseCase;
    private readonly GlobalState _state;
    private readonly IClipboard _clipboard;
    private readonly Func<DockPictureViewModel> _dockPictureFactory;
    private readonly Func<NewPictureWindowViewModel> _newPictureWindowFactory;

    private readonly IPullContextTracker _pullContextTracker;
    private readonly SessionRecoveryCoordinator? _coordinator;
    private readonly ISessionRecoverer? _recoverer;
    private readonly ISessionStorage? _sessionStorage;
    private readonly IImagePaletteExtractor? _imagePaletteExtractor;
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly Dictionary<DockPictureViewModel, CompositeDisposable> _pictureSubscriptions = new();
    private readonly Dictionary<PaletteTabViewModel, IDisposable> _paletteTabSubscriptions = new();

    private bool _isInitializing = true;
    private AppSettings? _appSettings;

    public ReactiveCommand<RxVoid, RxVoid> CopyCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> CutCommand { get; private set; }
    public ReactiveCommand<RxVoid, RxVoid> PasteCommand { get; private set; }

    public MainViewModel(
        GlobalState State,
        IClipboard clipboard,
        IBitmapAdapter<Avalonia.Media.Imaging.Bitmap> bitmapAdapter,
        IPictureRepository pictureRepository,
        IDrawStyleFactory drawStyleFactory,
        ITransformImageUseCase transformImageUseCase,
        IScalingImageUseCase scalingImageUseCase,
        ITransferImageToCanvasUseCase transferImageToCanvasUseCase,
        ITransferImageFromCanvasUseCase transferImageFromCanvasUseCase,
        IDrawingSessionProvider drawingSessionProvider,
        DrawableCanvasViewModel drawableCanvasViewModel,
        AnimationViewModel animationViewModel,
        DrawingSessionViewModel drawingSessionViewModel,
        PaletteContainerViewModel paletteContainerViewModel,
        IPictureFileIO pictureFileIO,
        IThemeDetector themeDetector,
        ILoadSettingsUseCase loadSettingsUseCase,
        ISaveSettingsUseCase saveSettingsUseCase,
        WelcomeViewModel welcomeViewModel,
        Func<DockPictureViewModel> dockPictureFactory,
        Func<NewPictureWindowViewModel> newPictureWindowFactory,
        IAppUpdater? appUpdater = null,
        CheckUpdateUseCase? checkUpdateUseCase = null,
        IPullContextTracker? pullContextTracker = null,
        SessionRecoveryCoordinator? sessionRecoveryCoordinator = null,
        ISessionRecoverer? sessionRecoverer = null,
        ISessionStorage? sessionStorage = null,
        IImagePaletteExtractor? imagePaletteExtractor = null)
    {
        _state = State;
        _clipboard = clipboard;
        _bitmapAdapter = bitmapAdapter;
        _pictureRepository = pictureRepository;
        _drawStyleFactory = drawStyleFactory;
        _transformImageUseCase = transformImageUseCase;
        _scalingImageUseCase = scalingImageUseCase;
        _transferImageToCanvasUseCase = transferImageToCanvasUseCase;
        _transferImageFromCanvasUseCase = transferImageFromCanvasUseCase;
        _drawingSessionProvider = drawingSessionProvider;
        _pictureFileIO = pictureFileIO;
        _themeDetector = themeDetector;
        _loadSettingsUseCase = loadSettingsUseCase;
        _saveSettingsUseCase = saveSettingsUseCase;
        _appUpdater = appUpdater;
        _checkUpdateUseCase = checkUpdateUseCase;
        WelcomeViewModel = welcomeViewModel;
        _dockPictureFactory = dockPictureFactory;
        _newPictureWindowFactory = newPictureWindowFactory;

        _pullContextTracker = pullContextTracker ?? new PullContextTracker();
        _coordinator = sessionRecoveryCoordinator;
        _recoverer = sessionRecoverer;
        _sessionStorage = sessionStorage;
        _imagePaletteExtractor = imagePaletteExtractor;

        if (_coordinator != null)
        {
            _coordinator.SetCaptureFactory(CaptureSession);
        }

        _isUpdateReadyHelper = null!;
        _imageBlender = null!;
        _imageTransfer = null!;
        _pullBlender = null!;
        _minCursorSizeList = null!;
        RecoveryPromptMessage = string.Empty;

        DrawableCanvasViewModel = drawableCanvasViewModel;
        AnimationViewModel = animationViewModel;
        DrawingSessionViewModel = drawingSessionViewModel;
        PaletteContainerViewModel = paletteContainerViewModel;

        SelectedThemeIndex = _themeDetector.GetActualThemeVariant() == Avalonia.Styling.ThemeVariant.Dark ? 1 : 0;

        welcomeViewModel.CreateNewPictureCommand.Subscribe(_ => CreateNewPictureCommand?.Execute().Subscribe());
        welcomeViewModel.OpenPictureCommand.Subscribe(_ =>
        {
            if (FileStorage != null)
            {
                LoadPictureCommand?.Execute(FileStorage).Subscribe();
            }
        });
        welcomeViewModel.OpenRecentFileCommand.Subscribe(async path =>
        {
            if (!System.IO.File.Exists(path))
            {
                // ファイルが存在しない場合はリストから削除して更新
                var settings = await _loadSettingsUseCase.ExecuteAsync();
                var item = settings.RecentFiles.FirstOrDefault(f => f.Path == path);
                if (item != null)
                {
                    settings.RecentFiles.Remove(item);
                    await _saveSettingsUseCase.ExecuteAsync(settings);
                    WelcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();
                }
                return;
            }

            if (await OpenOrActivatePictureAsync(new Uri(path)))
            {
                WelcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();
            }
        });
        welcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();

        LoadPictureCommand = ReactiveCommand.CreateFromTask<IFileStorage?>(ExecuteLoadPictureAsync);
        SavePictureCommand = ReactiveCommand.Create<IFileStorage?>(ExecuteSavePicture);
        SavePictureAsCommand = ReactiveCommand.Create<IFileStorage?>(ExecuteSavePictureAs);
        PictureActionCommand = ReactiveCommand.Create<PictureActions>(ExecutePictureAction);
        PutPaletteColorCommand = ReactiveCommand.Create<int>(_ => { });
        GetPaletteColorCommand = ReactiveCommand.Create<int>(_ => { });
        CreateNewPictureCommand = ReactiveCommand.Create(ExecuteCreateNewPicture);
        LoadPaletteCommand = ReactiveCommand.Create<IFileStorage>(_ => { });
        SavePaletteCommand = ReactiveCommand.Create<IFileStorage>(_ => { });
        PutBackgroundColorCommand = ReactiveCommand.Create(() => { });
        GetBackgroundColorCommand = ReactiveCommand.Create(() => { });
        ScalingCommand = ReactiveCommand.CreateFromTask(ExecuteScalingAsync);
        RequestCloseCommand = ReactiveCommand.CreateFromTask(RequestCloseAsync);
        RequestCloseCommand.ThrownExceptions.Subscribe(ex =>
            System.Diagnostics.Trace.WriteLine($"[MainViewModel] RequestCloseCommand error: {ex}"));
        DeselectCommand = ReactiveCommand.Create(() =>
        {
            DrawableCanvasViewModel.CommitSelection(true);
        });
        SwapColorsCommand = ReactiveCommand.Create(() =>
        {
            var temp = PenColor;
            PenColor = CurrentBackgroundColor.Value;
            CurrentBackgroundColor = new BackgroundColor(temp);
            RecordColorHistory(PenColor);
        });
        SelectTilePatternCommand = ReactiveCommand.Create<TilePattern>(pattern =>
        {
            SelectedTilePattern = pattern.WithOffsetX(IsTilePatternShiftedX ? 1 : 0);
        });
        SelectHistoryColorCommand = ReactiveCommand.Create<ArgbColor>(color =>
        {
            PenColor = color;
        });
        ResetDefaultColorsCommand = ReactiveCommand.Create(() =>
        {
            PenColor = new ArgbColor(255, 0, 0, 0); // 前景: 黒
            CurrentBackgroundColor = new BackgroundColor(new ArgbColor(255, 255, 255, 255)); // 背景: 白
        });
        IncreasePenWidthCommand = ReactiveCommand.Create(() =>
        {
            PenWidth = Math.Min(64, PenWidth + 1);
        });
        DecreasePenWidthCommand = ReactiveCommand.Create(() =>
        {
            PenWidth = Math.Max(1, PenWidth - 1);
        });
        SetPenWidthCommand = ReactiveCommand.Create<int>((size) =>
        {
            PenWidth = Math.Clamp(size, 1, 64);
        });
        SetDrawStyleCommand = ReactiveCommand.Create<DrawStyleType>((style) =>
        {
            DrawStyle = style;
        });
        TogglePixelGridCommand = ReactiveCommand.Create(() =>
        {
            IsShowPixelGrid = !IsShowPixelGrid;
        });
        ToggleCursorGridCommand = ReactiveCommand.Create(() =>
        {
            IsShowCursorGrid = !IsShowCursorGrid;
        });
        ToggleTransparencyCommand = ReactiveCommand.Create(() =>
        {
            IsTransparencyEnabled = !IsTransparencyEnabled;
        });
        ZoomInCommand = ReactiveCommand.Create(() =>
        {
            float current = Magnification.Value;
            foreach (float step in ZoomHelper.MagnificationSteps)
            {
                if (step > current)
                {
                    Magnification = new Magnification(step);
                    return;
                }
            }
        });
        ZoomOutCommand = ReactiveCommand.Create(() =>
        {
            float current = Magnification.Value;
            for (int i = ZoomHelper.MagnificationSteps.Length - 1; i >= 0; i--)
            {
                if (ZoomHelper.MagnificationSteps[i] < current)
                {
                    Magnification = new Magnification(ZoomHelper.MagnificationSteps[i]);
                    return;
                }
            }
        });
        ResetZoomCommand = ReactiveCommand.Create(() =>
        {
            Magnification = new Magnification(1f);
        });
        SetMagnificationCommand = ReactiveCommand.Create<float>((mag) =>
        {
            Magnification = new Magnification(mag);
        });
        CloseActivePictureCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            if (ActiveDockable is Dock.Model.Avalonia.Controls.Document doc && doc.DataContext is DockPictureViewModel vm)
            {
                bool canClose = await vm.ExecuteClosing();
                if (canClose)
                {
                    Pictures.Remove(vm);
                }
            }
        });
        ToggleAnimationPanelCommand = ReactiveCommand.Create(() =>
        {
            IsAnimationPanelExpanded = !IsAnimationPanelExpanded;
        });
        SetLayerStyleRgbCommand = ReactiveCommand.Create(() =>
        {
            ImageTransfer = new RGBToneImageTransfer();
            ImageBlender = new RGBOnlyImageBlender();
        });
        SetLayerStyleAlphaCommand = ReactiveCommand.Create(() =>
        {
            ImageTransfer = new AlphaToneImageTransfer();
            ImageBlender = new AlphaOnlyImageBlender();
        });
        SetLayerStyleArgbCommand = ReactiveCommand.Create(() =>
        {
            ImageTransfer = new DirectImageTransfer();
            ImageBlender = new DirectImageBlender();
        });
        IncreaseMinCursorSizeCommand = ReactiveCommand.Create(() =>
        {
            if (MinCursorSizeList != null && MinCursorSizeList.Count > 0)
            {
                int currentIdx = MinCursorSizeList.IndexOf(MinCursorWidth);
                if (currentIdx >= 0 && currentIdx < MinCursorSizeList.Count - 1)
                {
                    int next = MinCursorSizeList[currentIdx + 1];
                    MinCursorWidth = next;
                    MinCursorHeight = next;
                }
            }
        });
        DecreaseMinCursorSizeCommand = ReactiveCommand.Create(() =>
        {
            if (MinCursorSizeList != null && MinCursorSizeList.Count > 0)
            {
                int currentIdx = MinCursorSizeList.IndexOf(MinCursorWidth);
                if (currentIdx > 0)
                {
                    int prev = MinCursorSizeList[currentIdx - 1];
                    MinCursorWidth = prev;
                    MinCursorHeight = prev;
                }
            }
        });
        PushToActiveDockCommand = ReactiveCommand.Create(() =>
        {
            if (ActiveDockable is Dock.Model.Avalonia.Controls.Document doc && doc.DataContext is DockPictureViewModel vm)
            {
                // メインキャンバスの内容をドック側のカーソル位置へ転送・書き戻し (Push)
                Position targetPos = vm.GlobalState.CursorArea.RealPosition;
                OnPushFromDrawArea(vm, new PicturePushEventArgs(vm.PictureBuffer, targetPos));
            }
        });
        PullFromActiveDockCommand = ReactiveCommand.Create(() =>
        {
            if (ActiveDockable is Dock.Model.Avalonia.Controls.Document doc && doc.DataContext is DockPictureViewModel vm)
            {
                // ドック側のカーソル位置の画像をメインキャンバスへ再読み込み (Pull)
                Position targetPos = vm.GlobalState.CursorArea.RealPosition;
                OnPullToDrawArea(vm, new PicturePullEventArgs(vm.PictureBuffer, new PictureArea(targetPos, CursorSize)));
            }
        });
        CopyCommand = ReactiveCommand.CreateFromTask(() => Task.CompletedTask);
        CutCommand = ReactiveCommand.CreateFromTask(() => Task.CompletedTask);
        PasteCommand = ReactiveCommand.CreateFromTask(() => Task.CompletedTask);

        if (_appUpdater != null)
        {
            var canApplyUpdate = _appUpdater.StatusChanged
                .Select(status => status == UpdateStatus.ReadyToApply);
            ApplyUpdateCommand = ReactiveCommand.Create(() =>
            {
                _appUpdater.ApplyAndRestart();
            }, canApplyUpdate);

            _appUpdater.StatusChanged
                .Select(status => status == UpdateStatus.ReadyToApply)
                .ToProperty(this, nameof(IsUpdateReady), out _isUpdateReadyHelper);
        }
        else
        {
            ApplyUpdateCommand = ReactiveCommand.Create(() => { });
        }
        RestoreRecoveryCommand = ReactiveCommand.CreateFromTask(ExecuteRestoreRecoveryAsync);
        DiscardRecoveryCommand = ReactiveCommand.CreateFromTask(ExecuteDiscardRecoveryAsync);
        welcomeViewModel.ResumeLastSessionCommand = RestoreRecoveryCommand;
        welcomeViewModel.DiscardLastSessionCommand = DiscardRecoveryCommand;

        _selectedTilePattern = TilePattern.Solid;
        _isCompactToolPanelOpen = true;
        SetTouchCanvasModeCommand = ReactiveCommand.Create<TouchCanvasMode>(mode => TouchCanvasMode = mode);
        SetTouchDockModeCommand = ReactiveCommand.Create<TouchDockMode>(mode => TouchDockMode = mode);
        InitializeConnections();
        _ = LoadSettingsAsync();
        _ = UpdateClipboardStatusAsync();
        _ = InitializeAsync();
    }

    private async Task LoadSettingsAsync()
    {
        _isInitializing = true;
        _appSettings = await _loadSettingsUseCase.ExecuteAsync();
        if (_appSettings != null)
        {
            MinCursorWidth = _appSettings.GridWidth;
            MinCursorHeight = _appSettings.GridHeight;
        }
        _isInitializing = false;
    }

    private void InitializeConnections()
    {
        Pictures.CollectionChanged += Pictures_CollectionChanged;

        ImageBlender = new DirectImageBlender();
        ImageTransfer = new DirectImageTransfer();
        CurrentBackgroundColor = BackgroundColor.Default;
        _ = this.WhenAnyValue(x => x.CurrentBackgroundColor)
            .BindTo(this, x => x.DrawableCanvasViewModel.BackgroundColor);
        _ = this.WhenAnyValue(x => x.IsShowPixelGrid).BindTo(this, x => x.DrawableCanvasViewModel.IsShowPixelGrid);
        _ = this.WhenAnyValue(x => x.IsShowCursorGrid).BindTo(this, x => x.DrawableCanvasViewModel.IsShowCursorGrid);
        _ = this.WhenAnyValue(x => x.CursorSize).BindTo(this, x => x.DrawableCanvasViewModel.CursorSize);
        _ = this.WhenAnyValue(x => x.TouchCanvasMode).Subscribe(mode =>
        {
            DrawableCanvasViewModel.TouchCanvasMode = mode;
            this.RaisePropertyChanged(nameof(IsTouchCanvasDrawMode));
            this.RaisePropertyChanged(nameof(IsTouchCanvasEyedropperMode));
            this.RaisePropertyChanged(nameof(IsTouchCanvasPanMode));
        });
        _ = this.WhenAnyValue(x => x.TouchDockMode).Subscribe(mode =>
        {
            foreach (var vm in Pictures) vm.TouchDockMode = mode;
            this.RaisePropertyChanged(nameof(IsTouchDockPullMode));
            this.RaisePropertyChanged(nameof(IsTouchDockPushMode));
            this.RaisePropertyChanged(nameof(IsTouchDockPanMode));
        });
        _ = this.WhenAnyValue(x => x.IsTouchPaletteRegisterMode).Subscribe(reg => PaletteContainerViewModel.IsRegisterMode = reg);
        _ = this.WhenAnyValue(x => x.PenColor).Subscribe(color => PaletteContainerViewModel.SelectedColor = color);
        _ = this.WhenAnyValue(x => x.FileStorage).Subscribe(storage => PaletteContainerViewModel.FileStorage = storage);

        _ = this.WhenAnyValue(x => x.ImageBlender)
            .Subscribe(x => DrawableCanvasViewModel.ImageBlender = x);
        _ = DrawableCanvasViewModel.WhenAnyValue(x => x.ImageBlender)
            .Subscribe(x => ImageBlender = x);

        _ = this.WhenAnyValue(x => x.ImageTransfer)
            .Subscribe(x => DrawableCanvasViewModel.ImageTransfer = x);
        _ = DrawableCanvasViewModel.WhenAnyValue(x => x.ImageTransfer)
            .Subscribe(x => ImageTransfer = x);

        PullBlender = new DirectImageBlender();
        PenColor = DrawableCanvasViewModel.PenColor;
        _ = this.WhenAnyValue(x => x.PenColor)
            .Select(x => Color.FromArgb(x.Alpha, x.Red, x.Green, x.Blue))
            .BindTo(this, x => x.NowPenColor);

        _ = this.WhenAnyValue(x => x.PenColor)
            .Subscribe(x => DrawableCanvasViewModel.PenColor = x);

        _ = DrawableCanvasViewModel.WhenAnyValue(x => x.PenColor)
            .Subscribe(x => PenColor = x);

        SelectedTilePattern = DrawableCanvasViewModel.TilePattern;
        IsTilePatternShiftedX = SelectedTilePattern.OffsetX != 0;
        _ = this.WhenAnyValue(x => x.IsTilePatternShiftedX)
            .Subscribe(shifted => SelectedTilePattern = SelectedTilePattern.WithOffsetX(shifted ? 1 : 0));
        _ = this.WhenAnyValue(x => x.SelectedTilePattern)
            .Subscribe(pattern => DrawableCanvasViewModel.TilePattern = pattern);
        _ = DrawableCanvasViewModel.WhenAnyValue(x => x.TilePattern)
            .Subscribe(pattern =>
            {
                SelectedTilePattern = pattern;
                IsTilePatternShiftedX = pattern.OffsetX != 0;
            });

        MinCursorSizeList = new ObservableCollection<int>([8, 16, 24, 32, 48, 64]);
        MinCursorWidth = 32;
        MinCursorHeight = 32;
        _ = this.WhenAnyValue(x => x.MinCursorWidth, x => x.MinCursorHeight)
            .Subscribe(async _ =>
            {
                PictureSize size = new(MinCursorWidth, MinCursorHeight);
                CursorSize = size;
                foreach (DockPictureViewModel vm in Pictures)
                {
                    vm.MinCursorSize = size;
                }
                if (!_isInitializing)
                {
                    if (_appSettings != null)
                    {
                        _appSettings.GridWidth = MinCursorWidth;
                        _appSettings.GridHeight = MinCursorHeight;
                        await _saveSettingsUseCase.ExecuteAsync(_appSettings);
                    }
                }
            });

        _ = this.WhenAnyValue(x => x.CursorSize)
           .Subscribe(size =>
           {
               foreach (DockPictureViewModel vm in Pictures)
               {
                   vm.CursorSize = size;
               }
           });
        DrawStyle = DrawStyleType.FreeCurve;
        _ = this.WhenAnyValue(x => x.DrawStyle).Subscribe(drawStyle => DrawableCanvasViewModel.DrawStyle = ExecuteUpdateDrawStyle(drawStyle));

        _ = this.WhenAnyValue(x => x.IsTransparencyEnabled)
            .Subscribe(enabled =>
            {
                ImageBlender = enabled ? new AlphaImageBlender() : new DirectImageBlender();
                PullBlender = enabled ? new AlphaImageBlender() : new DirectImageBlender();
            });

        _ = this.WhenAnyValue(x => x.CurrentBackgroundColor)
            .Subscribe(color =>
            {
                foreach (var vm in Pictures)
                {
                    vm.BackgroundColor = color;
                }
            });

        this.WhenAnyValue(x => x.ActiveDockable)
            .Select(active => active is Dock.Model.Avalonia.Controls.Document doc && doc.DataContext is DockPictureViewModel vm
                ? vm.WhenAnyValue(x => x.PictureBuffer)
                : Observable.Return<Picture?>(null))
            .Switch()
            .BindTo(this, x => x.AnimationViewModel.ActivePicture);

        DrawableCanvasViewModel.Drew += (previous, now, previousArea, nowArea, affectedArea) =>
        {
            // TODO: DrawingSessionViewModel側で位置情報の復元も管理するようにリファクタリング予定
            DrawingSessionViewModel.Push(now, nowArea, previousArea, affectedArea, previous);
        };
        DrawableCanvasViewModel.ColorCommitted += RecordColorHistory;
        DrawableCanvasViewModel.ColorPicked += (_, e) => RecordColorHistory(e.NewColor);

        PutBackgroundColorCommand = ReactiveCommand.Create(() =>
        {
            CurrentBackgroundColor = new BackgroundColor(new ArgbColor(NowPenColor.A, NowPenColor.R, NowPenColor.G, NowPenColor.B));
        });
        GetBackgroundColorCommand = ReactiveCommand.Create(() =>
        {
            PenColor = CurrentBackgroundColor.Value;
            RecordColorHistory(PenColor);
        });

        PaletteContainerViewModel.OnApplyColor += OnApplyPaletteColor;
        PaletteContainerViewModel.OnFetchColor += OnFetchPaletteColor;
        PaletteContainerViewModel.OnReplaceColor += OnReplacePaletteColor;
        PaletteContainerViewModel.OnPaletteUpdated += OnPaletteUpdated;

        this.WhenAnyValue(x => x.IsAnimationPanelExpanded)
            .Where(expanded => !expanded)
            .Subscribe(_ => AnimationViewModel.IsAnimationMode = false);

        var canCopyCut = this.WhenAnyValue(
            x => x.DrawStyle,
            x => x.DrawableCanvasViewModel.IsRegionSelecting,
            (style, isSelecting) => style == DrawStyleType.RegionSelect && isSelecting);
        CopyCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            await DrawableCanvasViewModel.CopyCommand.Execute();
            HasClipboardPicture = true;
        }, canCopyCut);
        CutCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            await DrawableCanvasViewModel.CutCommand.Execute();
            HasClipboardPicture = true;
        }, canCopyCut);
        PasteCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            await DrawableCanvasViewModel.PasteCommand.Execute();
            DrawStyle = DrawStyleType.RegionSelect;
        }, this.WhenAnyValue(x => x.HasClipboardPicture));


        DrawingSessionViewModel.Undone += OnUndone;
        DrawingSessionViewModel.Redone += OnRedone;

        this.WhenAnyValue(x => x.ActiveDockable)
            .Subscribe(active =>
            {
                if (active is Dock.Model.Avalonia.Controls.Document doc && doc.DataContext is DockPictureViewModel vm)
                {
                    // ドキュメントが切り替わった時にキャンバスを初期化
                    // TODO: DrawingSessionProvider 側の切り替えと同期させる
                }
            });

        DrawableCanvasViewModel.OnDrew.Subscribe(_ => _coordinator?.NotifyDirty());

        PaletteContainerViewModel.Tabs.CollectionChanged += OnPaletteTabsCollectionChanged;
        foreach (var tab in PaletteContainerViewModel.Tabs)
        {
            SetupPaletteTab(tab);
        }
    }

    private void OnUndone(object? sender, UndoResult e)
    {
        DrawableCanvasViewModel.PictureBuffer = e.Session.Buffer;
        DrawableCanvasViewModel.SyncWithSession(true);
        SetPictureToDrawArea(e.Session.FetchPicture(ImageBlender));

        if (e.Item is DockActiveHistoryItem dockItem)
        {
            var vm = Pictures.FirstOrDefault(x => x.Id == dockItem.DockId);
            if (vm != null)
            {
                vm.PictureBuffer = dockItem.Before;
                vm.Edited = dockItem.BeforeEdited;
            }
        }
        else if (e.Item is PaletteHistoryItem paletteItem)
        {
            var tab = PaletteContainerViewModel.Tabs.FirstOrDefault(t => t.Id == paletteItem.TabId);
            if (tab != null)
            {
                tab.Palette = paletteItem.Before;
                PaletteContainerViewModel.SelectedTab = tab;
            }
        }
        _coordinator?.NotifyDirty();
    }

    private void OnRedone(object? sender, RedoResult e)
    {
        DrawableCanvasViewModel.PictureBuffer = e.Session.Buffer;
        DrawableCanvasViewModel.SyncWithSession(true);
        SetPictureToDrawArea(e.Session.FetchPicture(ImageBlender));

        if (e.Item is DockActiveHistoryItem dockItem)
        {
            var vm = Pictures.FirstOrDefault(x => x.Id == dockItem.DockId);
            if (vm != null)
            {
                vm.PictureBuffer = dockItem.After;
                vm.Edited = dockItem.AfterEdited;
            }
        }
        else if (e.Item is PaletteHistoryItem paletteItem)
        {
            var tab = PaletteContainerViewModel.Tabs.FirstOrDefault(t => t.Id == paletteItem.TabId);
            if (tab != null)
            {
                tab.Palette = paletteItem.After;
                PaletteContainerViewModel.SelectedTab = tab;
            }
        }
        _coordinator?.NotifyDirty();
    }

    public void DragOverPicture(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.None;
        e.Handled = false;

        if (e.DataTransfer.Contains(DataFormat.File) == false)
        {
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    public async void DropPicture(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File) == false)
        {
            return;
        }

        IEnumerable<IStorageItem>? files = e.DataTransfer.TryGetFiles();
        if (files is null)
        {
            return;
        }

        foreach (IStorageItem file in files)
        {
            if (IsSupportedImageFile(file))
            {
                await OpenOrActivatePictureAsync(file.Path, file as IStorageFile);
            }
            else if (IsSupportedPaletteFile(file))
            {
                if (file is IStorageFile storageFile)
                {
                    AvaloniaFileStorage.CacheFile(storageFile);
                }
                string palettePath = file.Path.IsAbsoluteUri && file.Path.IsFile
                    ? file.Path.LocalPath
                    : file.Path.ToString();
                PaletteContainerViewModel.LoadPalette(palettePath);
            }
        }
    }

    private bool IsSupportedPaletteFile(IStorageItem file)
    {
        return FileClassification.IsSupportedPalette(file.Name);
    }

    private bool IsSupportedImageFile(IStorageItem file)
    {
        return FileClassification.IsSupportedImage(file.Name);
    }

    private async Task ExecuteLoadPictureAsync(IFileStorage? storage)
    {
        var targetStorage = storage ?? FileStorage;
        if (targetStorage == null)
        {
            return;
        }
        Uri? result = await targetStorage.OpenFilePickerAsync();
        if (result == null)
        {
            return;
        }
        if (await OpenOrActivatePictureAsync(result))
        {
            WelcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();
        }
    }

    private async Task<bool> OpenOrActivatePictureAsync(Uri path, IStorageFile? storageFileToCache = null)
    {
        string pathStr = ResolveUriToPathString(path);
        var existing = FindOpenedPictureByPath(pathStr);
        if (existing != null)
        {
            PictureActivationRequested?.Invoke(this, existing);
            return false;
        }

        string normalizedKey = NormalizePathForComparison(pathStr);
        if (!string.IsNullOrEmpty(normalizedKey) && !_openingPaths.Add(normalizedKey))
        {
            return false;
        }

        try
        {
            if (storageFileToCache != null)
            {
                AvaloniaFileStorage.CacheFile(storageFileToCache);
            }

            DockPictureViewModel? newPicture = await OpenPicture(path);
            if (newPicture == null)
            {
                return false;
            }

            var openedWhileLoading = FindOpenedPictureByPath(pathStr);
            if (openedWhileLoading != null)
            {
                PictureActivationRequested?.Invoke(this, openedWhileLoading);
                return false;
            }

            Pictures.Add(newPicture);
            return true;
        }
        finally
        {
            if (!string.IsNullOrEmpty(normalizedKey))
            {
                _openingPaths.Remove(normalizedKey);
            }
        }
    }

    private static string ResolveUriToPathString(Uri path)
    {
        return path.IsAbsoluteUri ? (path.IsFile ? path.LocalPath : path.ToString()) : path.OriginalString;
    }

    private DockPictureViewModel? FindOpenedPictureByPath(string? rawPath)
    {
        string targetKey = NormalizePathForComparison(rawPath);
        if (string.IsNullOrEmpty(targetKey)) return null;

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var vm in Pictures)
        {
            if (vm.FilePath == null || vm.FilePath.IsEmpty()) continue;
            string existingKey = NormalizePathForComparison(vm.FilePath.ToString());
            if (!string.IsNullOrEmpty(existingKey) && string.Equals(existingKey, targetKey, comparison))
            {
                return vm;
            }
        }
        return null;
    }

    private static string NormalizePathForComparison(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;

        string candidate = rawPath.Trim();
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            if (!uri.IsFile) return uri.ToString();
            candidate = uri.LocalPath;
        }

        if (System.IO.Path.IsPathRooted(candidate))
        {
            try
            {
                return System.IO.Path.GetFullPath(candidate);
            }
            catch
            {
                return candidate;
            }
        }
        return candidate;
    }

    private void Pictures_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (DockPictureViewModel vm in e.NewItems)
            {
                SetupDockPicture(vm);
            }
        }
        if (e.OldItems != null)
        {
            foreach (DockPictureViewModel vm in e.OldItems)
            {
                CleanupDockPicture(vm);
            }
            if (Pictures.Count == 0)
            {
                WelcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();
                _ = _sessionStorage?.ClearSessionAsync();
            }
        }
        _coordinator?.NotifyDirty();
    }

    private void CleanupDockPicture(DockPictureViewModel vm)
    {
        vm.PicturePull -= OnPullToDrawArea;
        vm.PicturePush -= OnPushFromDrawArea;
        vm.PictureUpdate -= OnPictureUpdate;
        vm.PictureSave -= OnPictureSave;

        if (_pictureSubscriptions.Remove(vm, out var disposables))
        {
            disposables.Dispose();
        }

        if (_pullContextTracker.CurrentContext?.SourceDocumentId == vm.Id)
        {
            _pullContextTracker.ClearPullContext();
        }

        if (vm.FilePath != null && !vm.FilePath.IsEmpty() && FindOpenedPictureByPath(vm.FilePath.ToString()) == null)
        {
            AvaloniaFileStorage.InvalidateCache(vm.FilePath.ToString());
        }
    }

    private async Task<DockPictureViewModel?> OpenPicture(Uri path)
    {
        try
        {
            string pathStr = path.IsAbsoluteUri ? (path.IsFile ? path.LocalPath : path.ToString()) : path.OriginalString;
            FilePath filePath = new(pathStr);
            Picture? picture = await _pictureFileIO.LoadAsync(filePath);
            if (picture == null)
            {
                return null;
            }

            await TryExtractPaletteFromImageAsync(path, pathStr, filePath, picture);

            DockPictureViewModel vm = _dockPictureFactory();
            vm.Initialize(picture, filePath);
            return vm;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Eede] OpenPicture failed for path '{path}': {ex}");
            return null;
        }
    }

    private async Task TryExtractPaletteFromImageAsync(Uri uri, string pathStr, FilePath filePath, Picture picture)
    {
        if (_imagePaletteExtractor == null) return;

        try
        {
            Stream? stream = null;
            // 0. 物理ローカルファイルが存在する場合はディスク上の最新実ファイルを最優先で読み込む
            if (System.IO.Path.IsPathRooted(pathStr) && System.IO.File.Exists(pathStr))
            {
                stream = new FileStream(pathStr, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            // 1. 静的キャッシュから開く（Web版ドラッグ＆ドロップやファイルピッカー選択ファイルを確実に捕捉）
            if (stream == null)
            {
                stream = await AvaloniaFileStorage.TryOpenReadStreamStaticAsync(pathStr);
            }

            // 2. FileStorage から開く
            if (stream == null && FileStorage != null)
            {
                try
                {
                    stream = await FileStorage.OpenReadStreamAsync(uri);
                }
                catch
                {
                    // Fallback
                }
            }

            // 3. 物理ファイルから開く
            if (stream == null && System.IO.File.Exists(pathStr))
            {
                stream = new FileStream(pathStr, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            if (stream != null)
            {
                await using (stream.ConfigureAwait(false))
                {
                    string originalName = AvaloniaFileStorage.TryGetOriginalFileName(pathStr) ?? System.IO.Path.GetFileName(pathStr);
                    string extension = filePath.GetExtension();
                    if (string.IsNullOrEmpty(extension))
                    {
                        extension = FileClassification.GetExtension(originalName);
                    }

                    var extractionResult = await _imagePaletteExtractor.ExtractAsync(stream, picture, extension);
                    if (extractionResult != null)
                    {
                        string baseTitle = string.IsNullOrEmpty(originalName) ? "画像パレット" : originalName;
                        string title = extractionResult.Value.IsRepresentative
                            ? $"{baseTitle} (代表256色)"
                            : baseTitle;
                        PaletteContainerViewModel.OpenImportedPalette(extractionResult.Value.Palette, title, sourceIdentity: pathStr);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[MainViewModel] Failed to extract palette from image '{pathStr}': {ex.Message}");
        }
    }

    private void SetupDockPicture(DockPictureViewModel vm)
    {
        vm.PicturePull += OnPullToDrawArea;
        vm.PicturePush += OnPushFromDrawArea;
        vm.PictureUpdate += OnPictureUpdate;
        vm.BackgroundColor = CurrentBackgroundColor;
        vm.PictureSave += OnPictureSave;
        vm.MinCursorSize = new PictureSize(MinCursorWidth, MinCursorHeight);
        vm.CursorSize = CursorSize;
        vm.TouchDockMode = TouchDockMode;
        _ = this.WhenAnyValue(x => x.AnimationCursor).BindTo(vm, x => x.AnimationCursor);

        var disposables = new CompositeDisposable
        {
            vm.WhenAnyValue(x => x.Edited)
                .Skip(1)
                .Subscribe(_ => _coordinator?.NotifyDirty()),
            vm.WhenAnyValue(x => x.PictureBuffer)
                .Skip(1)
                .Subscribe(_ => _coordinator?.NotifyDirty())
        };
        _pictureSubscriptions[vm] = disposables;
    }

    private async void ExecuteCreateNewPicture()
    {
        NewPictureWindowViewModel store = _newPictureWindowFactory();
        NewPictureWindowViewModel result = await ShowCreateNewPictureModal.Handle(store);
        if (result.Result)
        {
            DockPictureViewModel vm = _dockPictureFactory();
            vm.Initialize(Picture.CreateEmpty(result.Size), FilePath.Empty());
            Pictures.Add(vm);
        }
    }

    private async Task ExecuteScalingAsync()
    {
        PictureArea? area = DrawableCanvasViewModel.IsRegionSelecting ? DrawableCanvasViewModel.SelectingArea : null;
        PictureSize size = area?.Size ?? DrawableCanvasViewModel.PictureBuffer.Previous.Size;

        ScalingDialogViewModel vm = new(size);
        ResizeContext? context = await ShowScalingModal.Handle(vm);
        if (context != null)
        {
            DrawingSession updated = _scalingImageUseCase.Execute(_drawingSessionProvider.CurrentSession, context);
            DrawingSessionViewModel.Sync(updated);
            DrawableCanvasViewModel.SyncWithSession(true);
            SetPictureToDrawArea(updated.CurrentPicture);
            _coordinator?.NotifyDirty();
        }
    }

    private void ExecuteSavePicture(IFileStorage? storage)
    {
        if (ActiveDockable is Dock.Model.Avalonia.Controls.Document doc)
        {
            if (doc.DataContext is DockPictureViewModel vm)
            {
                _ = vm.Save();
            }
        }
    }

    private void ExecuteSavePictureAs(IFileStorage? storage)
    {
        if (ActiveDockable is Dock.Model.Avalonia.Controls.Document doc)
        {
            if (doc.DataContext is DockPictureViewModel vm)
            {
                _ = vm.SaveAs();
            }
        }
    }

    private async Task OnPictureSave(object? sender, PictureSaveEventArgs e)
    {
        if (FileStorage == null)
        {
            e.Cancel();
            return;
        }
        SaveImageResult saveResult = e.IsSaveAs
            ? await e.File.SaveAsAsync(FileStorage)
            : await e.File.SaveAsync(FileStorage);
        if (saveResult.IsCanceled)
        {
            e.Cancel();
            return;
        }
        if (saveResult.IsSaved && saveResult.File != null)
        {
            e.UpdateFile(saveResult.File);

            var settings = await _loadSettingsUseCase.ExecuteAsync();
            settings.AddRecentFile(saveResult.File.Path.ToString(), DateTime.Now);
            await _saveSettingsUseCase.ExecuteAsync(settings);
            WelcomeViewModel.LoadRecentFilesCommand.Execute().Subscribe();
        }
    }

    private void OnPullToDrawArea(object? sender, PicturePullEventArgs args)
    {
        if (sender is not DockPictureViewModel vm)
        {
            return;
        }
        DrawableCanvasViewModel.CommitSelection(true);
        Picture updated = _transferImageToCanvasUseCase.Execute(
            vm.PictureBuffer,
            args.Rect);

        DrawingSessionViewModel.Push(updated, null, DrawableCanvasViewModel.SelectingArea);
        _pullContextTracker.SetPullContext(vm.Id, args.Rect);
        _coordinator?.NotifyDirty();
        CursorSize = args.Rect.Size;
    }

    private void SetPictureToDrawArea(Picture picture)
    {
        DrawableCanvasViewModel.SetPicture(picture);
        CursorSize = picture.Size;
    }

    private void OnPictureUpdate(object? sender, PictureUpdateEventArgs args)
    {
        if (sender is not DockPictureViewModel vm)
        {
            return;
        }
        // TODO: DockPictureViewModel 側も DrawingSession を持つようにリファクタリング予定
        vm.PictureBuffer = args.Updated;
    }

    private void OnPushFromDrawArea(object? sender, PicturePushEventArgs args)
    {
        if (sender is not DockPictureViewModel vm)
        {
            return;
        }

        DrawableCanvasViewModel.CommitSelection(true);
        Picture updated = _transferImageFromCanvasUseCase.Execute(
            vm.PictureBuffer,
            DrawableCanvasViewModel.PictureBuffer.Previous,
            args.Position,
            PullBlender);

        DrawingSessionViewModel.PushDockUpdate(vm.Id, args.Position, vm.PictureBuffer, updated, vm.Edited, true);

        vm.PictureBuffer = updated;
        vm.Edited = true;
        _pullContextTracker.ClearPullContext();
        _coordinator?.NotifyDirty();
    }

    private void ExecutePictureAction(PictureActions actionType)
    {
        DrawableCanvasViewModel.CommitSelection();
        PictureArea? area = DrawableCanvasViewModel.IsRegionSelecting ? DrawableCanvasViewModel.SelectingArea : null;
        var mode = GetAntiAliasMode(ImageBlender);
        Picture updated = area.HasValue ? _transformImageUseCase.Execute(
            DrawableCanvasViewModel.PictureBuffer.Previous,
            actionType,
            area.Value,
            mode
        ) : _transformImageUseCase.Execute(
            DrawableCanvasViewModel.PictureBuffer.Previous,
            actionType,
            mode
        );

        DrawingSessionViewModel.Push(updated, area, DrawableCanvasViewModel.SelectingArea);
        _coordinator?.NotifyDirty();
    }

    private AntiAliasMode GetAntiAliasMode(IImageBlender blender)
    {
        return blender switch
        {
            RGBOnlyImageBlender => AntiAliasMode.Rgb,
            AlphaOnlyImageBlender => AntiAliasMode.Alpha,
            _ => AntiAliasMode.Argb
        };
    }

    private DrawStyleType? _lastDrawStyle;
    private IDrawStyle ExecuteUpdateDrawStyle(DrawStyleType drawStyle)
    {
        if (_lastDrawStyle == drawStyle)
        {
            return DrawableCanvasViewModel.DrawStyle;
        }
        _lastDrawStyle = drawStyle;
        DrawableCanvasViewModel.IsRegionSelecting = false;
        var style = _drawStyleFactory.Create(drawStyle);
        if (style is RegionSelector regionSelector)
        {
            DrawableCanvasViewModel.SetupRegionSelector(regionSelector);
        }
        return style;
    }

    private ArgbColor OnApplyPaletteColor()
    {
        return PenColor;
    }

    private void OnFetchPaletteColor(ArgbColor color)
    {
        PenColor = color;
        RecordColorHistory(color);
    }

    private void RecordColorHistory(ArgbColor color)
    {
        for (int i = ColorHistory.Count - 1; i >= 0; i--)
        {
            if (color.EqualsArgb(ColorHistory[i]))
            {
                ColorHistory.RemoveAt(i);
            }
        }
        ColorHistory.Insert(0, color);
        while (ColorHistory.Count > MaxColorHistory)
        {
            ColorHistory.RemoveAt(ColorHistory.Count - 1);
        }
    }

    private void OnReplacePaletteColor(ArgbColor sourceColor, ArgbColor targetColor)
    {
        DrawableCanvasViewModel.CommitSelection();
        PictureArea? area = DrawableCanvasViewModel.IsRegionSelecting ? DrawableCanvasViewModel.SelectingArea : null;
        Picture current = DrawableCanvasViewModel.PictureBuffer.Previous;
        Picture updated = current.ReplaceColor(targetColor, sourceColor, area);
        if (ReferenceEquals(updated, current))
        {
            return;
        }

        DrawingSessionViewModel.Push(updated, area, DrawableCanvasViewModel.SelectingArea, default, current);
        _coordinator?.NotifyDirty();
    }

    private void OnPaletteUpdated(PaletteTabViewModel tab, Palette before, Palette after)
    {
        DrawingSessionViewModel.PushPaletteUpdate(tab.Id, before, after);
        _coordinator?.NotifyDirty();
    }

    private async Task RequestCloseAsync()
    {
        // 二重実行を防止
        if (IsCloseConfirmed)
        {
            return;
        }

        try
        {
            if (_coordinator != null)
            {
                await _coordinator.FlushAsync();
            }

            // 各PictureViewModelのクローズ確認処理を実行
            // 【重要】ToList() は意図的なスナップショット生成（削除・インライン化禁止）。
            // CloseCommand の非同期実行中に UI や Dock 側で Pictures コレクションが変更され、
            // InvalidOperationException (Collection was modified) が発生するのを防ぐために必須。
            var picturesSnapshot = Pictures.ToList();
            foreach (DockPictureViewModel picture in picturesSnapshot)
            {
                bool canClosePicture = await picture.CloseCommand.Execute().ToTask();
                if (!canClosePicture)
                {
                    return; // ユーザーがキャンセルしたため、処理を中断
                }
            }

            if (!await PaletteContainerViewModel.TryCloseAllAsync(FileStorage))
            {
                return;
            }

            if (_sessionStorage != null)
            {
                await _sessionStorage.MarkCleanExitAsync();
            }

            IsCloseConfirmed = true;
            // すべての確認が通ったら、Interactionを通じてViewに通知
            _ = await CloseWindowInteraction.Handle(Unit.Default);
        }
        finally
        {
        }
    }

    public async Task InitializeAsync()
    {
        if (_recoverer == null) return;

        try
        {
            if (await _recoverer.HasPendingRecoveryAsync())
            {
                var metadata = await _recoverer.GetRecoveryMetadataAsync();
                if (metadata != null)
                {
                    bool isCrash = await _recoverer.IsCrashRecoveryAsync();
                    WelcomeViewModel.SetPreviousSessionInfo(metadata, isCrash);

                    var docCount = metadata.Documents.Count;
                    var timeStr = metadata.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss");
                    RecoveryPromptMessage = isCrash
                        ? $"前回の未保存セッションが見つかりました（{docCount} 件のファイル、最終保存: {timeStr}）。"
                        : $"前回の作業セッションが見つかりました（{docCount} 件のファイル、最終保存: {timeStr}）。";
                }
            }
            else
            {
                WelcomeViewModel.ClearPreviousSessionInfo();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Eede] InitializeAsync recovery check failed: {ex}");
        }
    }

    public SessionCapture? CaptureSession()
    {
        if (!global::Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            return global::Avalonia.Threading.Dispatcher.UIThread.Invoke(CaptureSession);
        }

        if (Pictures.Count == 0) return null;

        var activeDocId = GetActiveDocumentId();
        var docSnapshots = CaptureDocumentSnapshots(out var picturesDict);
        var pullSnapshot = CapturePullSnapshot(picturesDict);
        var paletteSnapshot = CapturePaletteSnapshot();

        var sessionSnapshot = new SessionSnapshot(
            _sessionId,
            DateTimeOffset.UtcNow,
            activeDocId,
            docSnapshots,
            pullSnapshot,
            paletteSnapshot
        );

        return new SessionCapture(sessionSnapshot, picturesDict);
    }

    private string GetActiveDocumentId()
    {
        return (ActiveDockable as Dock.Model.Avalonia.Controls.Document)?.DataContext is DockPictureViewModel activeVm
            ? activeVm.Id
            : Pictures[0].Id;
    }

    private List<DocumentSnapshot> CaptureDocumentSnapshots(out Dictionary<string, Picture> picturesDict)
    {
        picturesDict = new Dictionary<string, Picture>();
        var docSnapshots = new List<DocumentSnapshot>();

        foreach (var picVm in Pictures)
        {
            string? payloadRef = null;
            if (ShouldSaveDocumentPayload(picVm))
            {
                payloadRef = $"doc_{picVm.Id}.png";
                picturesDict[payloadRef] = picVm.PictureBuffer;
            }

            string? filePathStr = picVm.FilePath?.IsEmpty() == false ? picVm.FilePath.ToString() : null;
            if (!string.IsNullOrEmpty(filePathStr))
            {
                // ブラウザ環境（WASM）または blob: 等の仮想URIの場合のみ、元のファイル名（hero.png等）を記録
                // デスクトップ環境の実在ローカルファイルは、復元時にディスクから再ロードできるようパス文字列を保持する
                if (OperatingSystem.IsBrowser() || (Uri.TryCreate(filePathStr, UriKind.Absolute, out var uri) && uri.Scheme != Uri.UriSchemeFile))
                {
                    string? originalName = AvaloniaFileStorage.TryGetOriginalFileName(filePathStr);
                    if (!string.IsNullOrEmpty(originalName))
                    {
                        filePathStr = originalName;
                    }
                }
            }

            var docSnapshot = new DocumentSnapshot(
                picVm.Id,
                filePathStr,
                picVm.Edited,
                picVm.PictureBuffer.Size,
                picVm.Magnification.Value,
                payloadRef
            );
            docSnapshots.Add(docSnapshot);
        }

        return docSnapshots;
    }

    private static bool ShouldSaveDocumentPayload(DockPictureViewModel picVm)
    {
        // 1. 編集済みの場合は、プラットフォームに関わらず必ずペイロードを保存
        if (picVm.Edited)
        {
            return true;
        }

        // 2. ブラウザ環境（WebAssembly / WASM）ではローカルディスクが存在しないため、未編集であっても必ず全画像を保存
        if (OperatingSystem.IsBrowser())
        {
            return true;
        }

        // 3. ファイルパスが存在しない新規作成画像の場合は、ディスクから再ロードできないためペイロードを保存
        if (picVm.FilePath == null || picVm.FilePath.IsEmpty())
        {
            return true;
        }

        // 4. ファイルパスが物理ローカルファイルとして実在しない場合（仮想URI、blob、非fileスキーム等）もディスクから再ロードできないため保存
        string pathStr = picVm.FilePath.ToString();
        if (Uri.TryCreate(pathStr, UriKind.Absolute, out var uri) && uri.Scheme != Uri.UriSchemeFile)
        {
            return true;
        }

        // デスクトップ環境で実在する物理ローカルファイルかつ未編集の場合は、容量節約のためペイロードをスキップ
        return false;
    }

    private PullSnapshot? CapturePullSnapshot(Dictionary<string, Picture> picturesDict)
    {
        var canvasPicture = DrawableCanvasViewModel.PictureBuffer?.Previous;
        if (canvasPicture == null) return null;

        var canvasPayloadRef = "canvas_pull.png";
        picturesDict[canvasPayloadRef] = canvasPicture;

        var pullContext = _pullContextTracker.CurrentContext;
        var sourceDocId = pullContext?.SourceDocumentId ?? GetActiveDocumentId();
        var sourceArea = pullContext?.SourceArea ?? new PictureArea(new Position(0, 0), canvasPicture.Size);
        bool hasUnpushed = pullContext != null;

        return new PullSnapshot(
            sourceDocId,
            sourceArea,
            hasUnpushedChanges: hasUnpushed,
            canvasPayloadRef
        );
    }

    private PaletteSnapshot CapturePaletteSnapshot()
    {
        var tabSnapshots = new List<PaletteTabSnapshot>();
        foreach (var tab in PaletteContainerViewModel.Tabs)
        {
            var colors = new List<ArgbColor>();
            tab.Palette.ForEach((c, i) => colors.Add(c));
            tabSnapshots.Add(new PaletteTabSnapshot(
                tab.FilePath,
                tab.IsDirty,
                colors,
                tab.CustomTitle,
                tab.IsClosable,
                tab.SourceIdentity
            ));
        }

        var activeTab = PaletteContainerViewModel.SelectedTab;
        var activeColors = new List<ArgbColor>();
        if (activeTab != null)
        {
            activeTab.Palette.ForEach((c, i) => activeColors.Add(c));
        }
        else
        {
            for (int i = 0; i < Palette.MAX_LENGTH; i++)
            {
                activeColors.Add(new ArgbColor(0, 0, 0, 0));
            }
        }
        int activeTabIndex = activeTab != null ? PaletteContainerViewModel.Tabs.IndexOf(activeTab) : 0;
        if (activeTabIndex < 0) activeTabIndex = 0;

        return new PaletteSnapshot(
            PenColor,
            activeTabIndex,
            activeColors,
            tabSnapshots
        );
    }

    private async Task ExecuteRestoreRecoveryAsync()
    {
        if (_recoverer == null) return;

        try
        {
            var restored = await _recoverer.RestoreSessionAsync();

            var docMap = await RestoreDocumentsAsync(restored.Documents, restored.Snapshot.ActiveDocumentId);
            RestorePullState(restored.PullState, docMap);
            RestorePaletteState(restored.PaletteState);

            if (restored.CorruptedDocuments.Count > 0)
            {
                var corruptedNames = string.Join(", ", restored.CorruptedDocuments.Select(c => c.Snapshot.DocumentId));
                RecoveryPromptMessage = $"一部のファイル（{corruptedNames}）は破損していたため復元できませんでした。";
                return;
            }

            IsRecoveryPromptVisible = false;
            WelcomeViewModel.ClearPreviousSessionInfo();
            if (_sessionStorage != null)
            {
                await _sessionStorage.ClearSessionAsync();
            }
        }
        catch (Exception ex)
        {
            RecoveryPromptMessage = $"セッションの復元中にエラーが発生しました: {ex.Message}";
            System.Diagnostics.Trace.WriteLine($"[Eede] RestoreSession failed: {ex}");
        }
    }

    private async Task<Dictionary<string, DockPictureViewModel>> RestoreDocumentsAsync(
        IReadOnlyList<RestoredDocument> documents,
        string activeDocumentId)
    {
        var docMap = new Dictionary<string, DockPictureViewModel>();

        foreach (var doc in documents)
        {
            var vm = _dockPictureFactory();
            var filePath = string.IsNullOrEmpty(doc.Snapshot.OriginalFilePath)
                ? FilePath.Empty()
                : new FilePath(doc.Snapshot.OriginalFilePath);

            Picture pictureToUse = doc.Picture;
            // ペイロードが無く（未編集でスナップショット保存された既存ファイル）、ファイルパスが存在する場合はディスクから実画像を再ロード
            if (doc.Snapshot.ImagePayloadRef is null && !filePath.IsEmpty())
            {
                try
                {
                    var loaded = await _pictureFileIO.LoadAsync(filePath);
                    if (loaded == null && !System.IO.Path.IsPathRooted(filePath.ToString()))
                    {
                        // 過去のセッションデータ等で相対パス（ファイル名単体）になっている場合、RecentFilesから同名ファイルを探索して救済
                        _appSettings ??= await _loadSettingsUseCase.ExecuteAsync();
                        var candidate = _appSettings?.RecentFiles
                            .FirstOrDefault(f => string.Equals(System.IO.Path.GetFileName(f.Path), filePath.ToString(), StringComparison.OrdinalIgnoreCase));
                        if (candidate != null && System.IO.File.Exists(candidate.Path))
                        {
                            filePath = new FilePath(candidate.Path);
                            loaded = await _pictureFileIO.LoadAsync(filePath);
                        }
                    }

                    if (loaded != null)
                    {
                        pictureToUse = loaded;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"[Eede] RestoreDocuments: Failed to reload original file '{filePath}': {ex.Message}");
                }
            }

            vm.Initialize(pictureToUse, filePath);
            vm.Id = doc.Snapshot.DocumentId;
            vm.Edited = doc.Snapshot.IsEdited;
            vm.Magnification = new Magnification(doc.Snapshot.Magnification);

            if (!filePath.IsEmpty() && pictureToUse != null)
            {
                try
                {
                    var codec = new Infrastructure.Pictures.SkiaSharpPictureCodec();
                    var pngBytes = codec.EncodeToPng(pictureToUse);
                    AvaloniaFileStorage.RegisterCacheData(filePath.ToString(), pngBytes, filePath.ToString());
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"[Eede] Failed to register restored picture to static cache: {ex.Message}");
                }
            }

            Pictures.Add(vm);
            docMap[doc.Snapshot.DocumentId] = vm;
        }

        return docMap;
    }

    private void RestorePullState(
        RestoredPullState? pullState,
        IReadOnlyDictionary<string, DockPictureViewModel> docMap)
    {
        if (pullState == null) return;

        var snapshot = pullState.Snapshot;
        var canvasPicture = pullState.CanvasPicture;
        if (canvasPicture == null && docMap.TryGetValue(snapshot.SourceDocumentId, out var sourceVm))
        {
            canvasPicture = _transferImageToCanvasUseCase.Execute(sourceVm.PictureBuffer, snapshot.SourceArea);
        }

        if (canvasPicture != null)
        {
            DrawingSessionViewModel.Sync(new DrawingSession(canvasPicture));
            DrawableCanvasViewModel.SyncWithSession(true);
            SetPictureToDrawArea(canvasPicture);

            if (snapshot.HasUnpushedChanges && docMap.ContainsKey(snapshot.SourceDocumentId))
            {
                _pullContextTracker.SetPullContext(snapshot.SourceDocumentId, snapshot.SourceArea);
            }
        }
    }

    private void RestorePaletteState(PaletteSnapshot? paletteState)
    {
        if (paletteState == null) return;

        PenColor = paletteState.SelectedColor;

        if (paletteState.Tabs.Count > 0)
        {
            var restoredTabs = new List<PaletteTabViewModel>();
            int mappedActiveIndex = -1;

            for (int i = 0; i < paletteState.Tabs.Count; i++)
            {
                var tabSnapshot = paletteState.Tabs[i];
                if (tabSnapshot.Colors.Count == Palette.MAX_LENGTH)
                {
                    var palette = Palette.FromColors(tabSnapshot.Colors.ToArray());
                    var newTab = new PaletteTabViewModel(
                        palette,
                        tabSnapshot.FilePath,
                        tabSnapshot.IsClosable,
                        tabSnapshot.CustomTitle,
                        tabSnapshot.SourceIdentity
                    );
                    newTab.IsDirty = tabSnapshot.IsDirty;
                    if (i == paletteState.ActiveTabIndex)
                    {
                        mappedActiveIndex = restoredTabs.Count;
                    }
                    restoredTabs.Add(newTab);
                }
            }

            PaletteContainerViewModel.RestoreTabs(restoredTabs, mappedActiveIndex);
        }
        else
        {
            // 旧スナップショットとの後方互換性フォールバック（Tabsが空の場合）
            if (paletteState.PaletteColors.Count == Palette.MAX_LENGTH)
            {
                var palette = Palette.FromColors(paletteState.PaletteColors.ToArray());
                var tabIndex = paletteState.ActiveTabIndex;
                if (tabIndex >= 0 && tabIndex < PaletteContainerViewModel.Tabs.Count)
                {
                    PaletteContainerViewModel.Tabs[tabIndex].Palette = palette;
                    PaletteContainerViewModel.SelectedTab = PaletteContainerViewModel.Tabs[tabIndex];
                }
                else if (tabIndex == 0 && PaletteContainerViewModel.Tabs.Count > 0)
                {
                    PaletteContainerViewModel.Tabs[0].Palette = palette;
                    PaletteContainerViewModel.SelectedTab = PaletteContainerViewModel.Tabs[0];
                }
            }
        }
    }

    private async Task ExecuteDiscardRecoveryAsync()
    {
        if (_recoverer != null)
        {
            await _recoverer.DiscardSessionAsync();
        }
        IsRecoveryPromptVisible = false;
        WelcomeViewModel.ClearPreviousSessionInfo();
    }

    private void OnPaletteTabsCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
        {
            foreach (var sub in _paletteTabSubscriptions.Values)
            {
                sub.Dispose();
            }
            _paletteTabSubscriptions.Clear();
            foreach (var tab in PaletteContainerViewModel.Tabs)
            {
                SetupPaletteTab(tab);
            }
            _coordinator?.NotifyDirty();
            return;
        }

        if (e.NewItems != null)
        {
            foreach (PaletteTabViewModel tab in e.NewItems)
            {
                SetupPaletteTab(tab);
            }
        }
        if (e.OldItems != null)
        {
            foreach (PaletteTabViewModel tab in e.OldItems)
            {
                CleanupPaletteTab(tab);
            }
        }
        _coordinator?.NotifyDirty();
    }

    private void SetupPaletteTab(PaletteTabViewModel tab)
    {
        if (_paletteTabSubscriptions.Remove(tab, out var existing))
        {
            existing.Dispose();
        }
        var subscription = tab.WhenAnyValue(x => x.Palette)
            .Skip(1)
            .Subscribe(_ => _coordinator?.NotifyDirty());
        _paletteTabSubscriptions[tab] = subscription;
    }

    private void CleanupPaletteTab(PaletteTabViewModel tab)
    {
        if (_paletteTabSubscriptions.Remove(tab, out var subscription))
        {
            subscription.Dispose();
        }
    }

    public async Task UpdateClipboardStatusAsync()
    {
        try
        {
            var hasPicture = await _clipboard.HasPictureAsync();
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                HasClipboardPicture = hasPicture;
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to check clipboard: {ex.Message}");
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                HasClipboardPicture = false;
            });
        }
    }
}




