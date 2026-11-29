using Avalonia;
using Avalonia.Data;
using Dock.Model.Avalonia.Controls;
using Eede.Application.Pictures;
using Eede.Presentation.ViewModels.DataDisplay;
using ReactiveUI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;


namespace Eede.Presentation.Views.DataDisplay
{
#nullable enable

    public class PictureDock : DocumentDock
    {
        private readonly Dictionary<DockPictureViewModel, (PictureDocument Document, IDisposable FilePathSubscription)> _documentEntries = new();
        private readonly HashSet<PictureDocument> _closingDocuments = new();

        public static readonly DirectProperty<PictureDock, IList?> PicturesProperty =
            AvaloniaProperty.RegisterDirect<PictureDock, IList?>(
                nameof(Pictures),
                o => o.Pictures,
                (o, v) => o.Pictures = v);
        private IList? pictures;

        public IList? Pictures
        {
            get => pictures;
            set => SetAndRaise(PicturesProperty, ref pictures, value);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            if (change.Property == PicturesProperty)
            {
                if (change.OldValue is INotifyCollectionChanged oldValue)
                {
                    oldValue.CollectionChanged -= Pictures_CollectionChanged;
                }
                if (change.NewValue is INotifyCollectionChanged newValue)
                {
                    newValue.CollectionChanged += Pictures_CollectionChanged;
                }
            }
            base.OnPropertyChanged(change);
        }

        public bool ActivateDocument(DockPictureViewModel vm)
        {
            PictureDocument? document = _documentEntries.TryGetValue(vm, out var entry)
                ? entry.Document
                : VisibleDockables?.OfType<PictureDocument>().FirstOrDefault(d => ReferenceEquals(d.DataContext, vm));
            if (document == null) return false;

            Factory?.SetActiveDockable(document);
            Factory?.SetFocusedDockable(this, document);
            return true;
        }

        private void Pictures_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (DocumentTemplate?.Content is null || e.NewItems is null) return;
                    foreach (var vm in e.NewItems.OfType<DockPictureViewModel>())
                    {
                        AddDocumentFor(vm);
                    }
                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems is null) break;
                    foreach (var vm in e.OldItems.OfType<DockPictureViewModel>())
                    {
                        CleanupDocument(vm);
                    }
                    break;

                case NotifyCollectionChangedAction.Reset:
                    foreach (var vm in _documentEntries.Keys.ToList())
                    {
                        CleanupDocument(vm);
                    }
                    break;
            }

            RecomputeDisambiguation();
        }

        private void AddDocumentFor(DockPictureViewModel vm)
        {
            if (_documentEntries.ContainsKey(vm))
            {
                ActivateDocument(vm);
                return;
            }

            PictureDocument document = new()
            {
                DataContext = vm,
                CanFloat = false,
                Title = vm.Title,
                Subject = vm.Subject,
                Content = DocumentTemplate!.Content
            };
            _ = document.Bind(PictureDocument.ClosingActionProperty, new Binding { Source = vm, Path = nameof(vm.OnClosing) });
            _ = document.Bind(PictureDocument.ClosableProperty, new Binding { Source = vm, Path = nameof(vm.Closable) });
            _ = document.Bind(PictureDocument.SaveAlertResultProperty, new Binding { Source = vm, Path = nameof(vm.SaveAlertResult) });
            _ = document.Bind(TitleProperty, new Binding { Source = vm, Path = nameof(vm.Title) });
            _ = document.Bind(PictureDocument.ToolTipTextProperty, new Binding { Source = vm, Path = nameof(vm.ToolTipText) });

            document.CloseAction = () =>
            {
                if (!_closingDocuments.Add(document)) return;
                try
                {
                    Pictures?.Remove(vm);
                }
                finally
                {
                    _closingDocuments.Remove(document);
                }
            };

            IDisposable filePathSub = vm.WhenAnyValue(x => x.FilePath).Subscribe(_ => RecomputeDisambiguation());
            document.Factory = Factory;
            vm.RequestClose += document.OpenSaveAlertDialog;
            _documentEntries[vm] = (document, filePathSub);

            Factory?.AddDockable(this, document);
            Factory?.SetActiveDockable(document);
            Factory?.SetFocusedDockable(this, document);
        }

        private void CleanupDocument(DockPictureViewModel vm)
        {
            vm.Enabled = false;

            PictureDocument? document = null;
            if (_documentEntries.Remove(vm, out var entry))
            {
                document = entry.Document;
                entry.FilePathSubscription.Dispose();
            }
            else if (VisibleDockables != null)
            {
                document = VisibleDockables.OfType<PictureDocument>().FirstOrDefault(d => ReferenceEquals(d.DataContext, vm));
            }

            if (document == null) return;

            vm.RequestClose -= document.OpenSaveAlertDialog;
            document.CloseAction = null;

            if (!_closingDocuments.Contains(document) && VisibleDockables?.Contains(document) == true)
            {
                Factory?.RemoveDockable(document, true);
            }
        }

        private void RecomputeDisambiguation()
        {
            if (Pictures != null)
            {
                TitleDisambiguator.Recompute(Pictures.OfType<DockPictureViewModel>());
            }
        }
    }
}
