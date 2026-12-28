using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Paddock.App.Desktop;
using Paddock.App.Dialogs;
using Paddock.App.Infrastructure;
using Paddock.App.Interop;
using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.App.Paddocks;

public partial class PaddockWindow : Window
{
    private const double TitleHeightDip = 30;

    private readonly IPaddockHost _host;
    private readonly ShellContextMenu _shellMenu = new();
    private readonly DispatcherTimer _collapseTimer;

    private IntPtr _hwnd;
    private bool _ownedByDesktop, _raising;
    private PixelRect _rect;
    private double _monitorScale = 1;

    // move / resize state
    private Native.POINT _dragStartCursor;
    private PixelRect _dragStartRect;
    private bool _moving, _resizing;
    private bool _fitQueued;

    // item drag state
    private Point _itemPressPoint;
    private ItemViewModel? _pressedItem;

    public PaddockViewModel ViewModel { get; }
    public PixelRect Rect => _rect;
    public double MonitorScale => _monitorScale;

    public PaddockWindow(PaddockViewModel vm, IPaddockHost host)
    {
        InitializeComponent();
        ViewModel = vm;
        _host = host;
        DataContext = vm;
        ApplySettings();

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (!Root.IsMouseOver && ViewModel.HoverExpanded) SetHoverExpanded(false);
        };

        SourceInitialized += OnSourceInitialized;
        DpiChanged += (_, _) => ApplyScale();

        TitleBar.MouseLeftButtonDown += TitleDown;
        TitleBar.MouseMove += TitleMove;
        TitleBar.MouseLeftButtonUp += TitleUp;
        TitleBar.MouseRightButtonUp += (_, e) => { ShowPaddockMenu(); e.Handled = true; };
        CollapseButton.Click += (_, _) => ToggleCollapsed();
        UpButton.Click += (_, _) => { ViewModel.NavigateUp(); _host.ConfigChanged(ViewModel, reassignItems: true); };

        foreach (var thumb in new[] { RightEdge, BottomEdge, Corner })
        {
            thumb.DragStarted += ResizeStarted;
            thumb.DragDelta += ResizeDelta;
            thumb.DragCompleted += (_, _) => ResizeCompleted(heightChosen: thumb == BottomEdge);
        }

        Root.MouseEnter += (_, _) => { _collapseTimer.Stop(); if (ViewModel.Collapsed && _host.Settings.RollupOnHover) SetHoverExpanded(true); };
        Root.MouseLeave += (_, _) => { if (ViewModel.HoverExpanded) _collapseTimer.Start(); };

        ItemList.PreviewMouseLeftButtonDown += ItemPress;
        ItemList.PreviewMouseMove += ItemMove;
        ItemList.MouseDoubleClick += ItemDoubleClick;
        ItemList.PreviewMouseRightButtonUp += ItemRightClick;
        ItemList.PreviewKeyDown += OnKey;
        Body.MouseRightButtonUp += (_, e) => { if (!e.Handled) { ShowPaddockMenu(); e.Handled = true; } };

        // Ctrl + mouse wheel resizes icons, like on Explorer's desktop.
        Root.PreviewMouseWheel += (_, e) =>
        {
            if (!Native.CtrlDown) return;
            _host.StepIconSize(ViewModel, e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        };

        Root.DragOver += OnDragOver;
        Root.Drop += OnDrop;
        SizeChanged += (_, _) => UpdateColumns();
        // Items, icon size, view, folder or width changed: all of them end up in a new content or viewport size.
        ItemList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0) QueueFitHeight();
        }));
        IsVisibleChanged += (_, _) => QueueFitHeight(); // nothing is measured while hidden
        UpdateCollapseGlyph();
    }

    private const double SizeColumnFrom = 220, DateColumnFrom = 300; // paddock width in DIP; below, names need the space

    private void UpdateColumns()
    {
        Resources["SizeColumn"] = ActualWidth >= SizeColumnFrom ? Visibility.Visible : Visibility.Collapsed;
        Resources["DateColumn"] = ActualWidth >= DateColumnFrom ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ApplySettings()
    {
        ApplyView();
        var size = _host.IconSizeFor(ViewModel);
        Resources["IconSize"] = (double)size;
        Resources["TileWidth"] = Math.Max(68, size + 32d);
    }

    private void ApplyView()
    {
        var list = ViewModel.ShowAsList;
        var template = (DataTemplate)Resources[list ? "RowTemplate" : "TileTemplate"];
        if (ItemList.ItemTemplate == template) return;
        ItemList.ItemsPanel = (ItemsPanelTemplate)Resources[list ? "RowPanel" : "TilePanel"];
        ItemList.ItemContainerStyle = (Style)Resources[list ? "Row" : "Tile"];
        ItemList.ItemTemplate = template;
    }

    // --- window setup --------------------------------------------------------------------------------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(_hwnd);
        source.AddHook(WndProc);
        WindowOrderLog.Register(_hwnd);
        Closed += (_, _) => WindowOrderLog.Unregister(_hwnd);
        DarkMode.Allow(_hwnd); // context menus owned by this window follow the system dark mode

        // Tool window: no taskbar button, not in Alt+Tab. It may be activated (keyboard: Del, F2, ...),
        // but WndProc keeps it at desktop level when that happens.
        var ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex = (ex | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW;
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));

        var desktop = _host.DesktopHostWindow;
        if (_host.Settings.AttachMode == AttachMode.Desktop && desktop != IntPtr.Zero)
        {
            // Owned by the desktop window: Windows keeps owned windows directly above their owner, so paddocks sit
            // above the wallpaper, below applications, and come along when Win+D raises the desktop.
            // (Child windows of Explorer's desktop don't render WPF's layered/transparent windows.)
            Native.SetWindowLongPtr(_hwnd, Native.GWLP_HWNDPARENT, desktop);
            _ownedByDesktop = Native.GetWindowLongPtr(_hwnd, Native.GWLP_HWNDPARENT) == desktop;
            if (!_ownedByDesktop) Log.Warn(L.T($"Paddock \"{ViewModel.Title}\" konnte nicht an den Desktop gebunden werden, nutze BottomMost.",
                $"Paddock \"{ViewModel.Title}\" could not be attached to the desktop, using BottomMost."));
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Native.WM_WINDOWPOSCHANGING) return IntPtr.Zero;

        var pos = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
        if ((pos.flags & Native.SWP_NOZORDER) != 0 || _raising) return IntPtr.Zero;
        var requested = pos;

        // Fallback mode: stay at the bottom whatever anyone else does.
        // Owned mode: activation (a click) is the only reorder without SWP_NOACTIVATE. Refuse it, or Windows raises
        // this paddock and then all others with it, since they share an owner, above the user's windows.
        // The same happens when another window of that owner comes to the front, e.g. a dialog of the desktop: stay in place.
        // Other reorders (e.g. Win+D raising the desktop together with its owned windows) must pass unchanged.
        string answer;
        if (!_ownedByDesktop || pos.hwndInsertAfter == Native.HWND_TOP) (pos.hwndInsertAfter, answer) = (Native.HWND_BOTTOM, "to BOTTOM");
        else if ((pos.flags & Native.SWP_NOACTIVATE) == 0) (pos.flags, answer) = (pos.flags | Native.SWP_NOZORDER, "refused");
        else if (pos.hwndInsertAfter != Native.HWND_BOTTOM && DesktopLevel.StaysInPlace(hwnd))
        {
            (pos.flags, answer) = (pos.flags | Native.SWP_NOZORDER, "refused (moved along)");
            Dispatcher.BeginInvoke(DispatcherPriority.Background, ComeBackToDesktop);
        }
        else answer = "unchanged";
        WindowOrderLog.Reorder(hwnd, requested, _ownedByDesktop, answer);
        if (answer == "unchanged") return IntPtr.Zero;
        System.Runtime.InteropServices.Marshal.StructureToPtr(pos, lParam, false);
        return IntPtr.Zero;
    }

    /// <summary>
    /// After a refused reorder: should the desktop have been the one that came up after all, follow it. Otherwise it would
    /// cover the paddock.
    /// </summary>
    private void ComeBackToDesktop()
    {
        if (!_ownedByDesktop || !Native.IsWindow(_hwnd) || !DesktopLevel.IsBehindDesktop(_hwnd)) return;
        _raising = true;
        try
        {
            var above = Native.GetWindow(Native.GetWindow(_hwnd, Native.GW_OWNER), Native.GW_HWNDPREV); // none: to the top
            Native.SetWindowPos(_hwnd, above, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            WindowOrderLog.Note($"paddock 0x{_hwnd:X}: was behind the desktop, raised again");
        }
        finally { _raising = false; }
    }

    /// <summary>Positions the paddock (screen pixels). Height shrinks to the title bar while rolled up.</summary>
    public void PlaceAt(PixelRect rect)
    {
        _rect = rect;
        var monitor = LayoutResolver.MonitorAt(rect.CenterX, rect.CenterY, _host.Monitors);
        _monitorScale = monitor.DpiScale;
        ApplyScale();
        ApplyBounds();
    }

    private void ApplyBounds()
    {
        if (_hwnd == IntPtr.Zero) return;
        var height = ViewModel.ShowContent ? _rect.Height : (int)Math.Ceiling(TitleHeightDip * _monitorScale) + 2;
        // HWND_BOTTOM: a newly shown window starts on top of everything; push it down to just above its owner.
        Native.SetWindowPos(_hwnd, Native.HWND_BOTTOM, _rect.X, _rect.Y, _rect.Width, height, Native.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Safety net for mixed-DPI setups: if WPF's DPI for this window differs from the monitor the paddock is on
    /// (e.g. while a DPI change is still pending), scale the content to match.
    /// </summary>
    private void ApplyScale()
    {
        var wpfScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var factor = _monitorScale / wpfScale;
        Root.LayoutTransform = Math.Abs(factor - 1) < 0.01 ? Transform.Identity : new ScaleTransform(factor, factor);
    }

    // --- move ----------------------------------------------------------------------------------------

    private void TitleDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindAncestor<Button>(d) is not null) return;
        if (e.ClickCount == 2) { ToggleCollapsed(); return; }
        Native.GetCursorPos(out _dragStartCursor);
        _dragStartRect = _rect;
        _moving = false;
        TitleBar.CaptureMouse();
        e.Handled = true;
    }

    private void TitleMove(object sender, MouseEventArgs e)
    {
        if (!TitleBar.IsMouseCaptured) return;
        Native.GetCursorPos(out var now);
        var dx = now.X - _dragStartCursor.X;
        var dy = now.Y - _dragStartCursor.Y;
        if (!_moving && Math.Abs(dx) + Math.Abs(dy) < 4) return;
        _moving = true;
        var moved = _dragStartRect with { X = _dragStartRect.X + dx, Y = _dragStartRect.Y + dy };
        PlaceAt(_host.ConstrainRect(ViewModel.Id, moved, resizing: false, snap: !Native.AltDown));
    }

    private void TitleUp(object sender, MouseButtonEventArgs e)
    {
        if (!TitleBar.IsMouseCaptured) return;
        TitleBar.ReleaseMouseCapture();
        if (_moving) _host.PlacementChanged(ViewModel, _rect);
        _moving = false;
        QueueFitHeight(); // other room below it now
    }

    // --- resize --------------------------------------------------------------------------------------

    private void ResizeStarted(object sender, DragStartedEventArgs e)
    {
        Native.GetCursorPos(out _dragStartCursor);
        _dragStartRect = _rect;
        _resizing = true;
        if (ViewModel.Collapsed) { ViewModel.Collapsed = false; UpdateCollapseGlyph(); }
    }

    private void ResizeDelta(object sender, DragDeltaEventArgs e)
    {
        Native.GetCursorPos(out var now);
        var dx = sender == BottomEdge ? 0 : now.X - _dragStartCursor.X;
        var dy = sender == RightEdge ? 0 : now.Y - _dragStartCursor.Y;
        var min = (int)(LayoutResolver.MinWidth * _monitorScale);
        var resized = _dragStartRect with
        {
            Width = Math.Max(min, _dragStartRect.Width + dx),
            Height = Math.Max((int)(LayoutResolver.MinHeight * _monitorScale), _dragStartRect.Height + dy),
        };
        PlaceAt(_host.ConstrainRect(ViewModel.Id, resized, resizing: true, snap: !Native.AltDown));
    }

    private void ResizeCompleted(bool heightChosen)
    {
        _resizing = false;
        // The lower edge sets a height of the user's own; the corner is also used just for the width.
        if (heightChosen && _rect.Height != _dragStartRect.Height) ViewModel.Config.AutoHeight = false;
        _host.PlacementChanged(ViewModel, _rect);
        QueueFitHeight();
    }

    // --- automatic height ----------------------------------------------------------------------------

    private void ToggleAutoHeight()
    {
        ViewModel.Config.AutoHeight = !ViewModel.Config.AutoHeight;
        _host.ConfigChanged(ViewModel, reassignItems: false);
        QueueFitHeight();
    }

    internal void QueueFitHeight()
    {
        if (!ViewModel.Config.AutoHeight || _fitQueued) return;
        _fitQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FitHeight); // after the layout pass
    }

    private void FitHeight()
    {
        _fitQueued = false;
        if (!ViewModel.Config.AutoHeight || !ViewModel.IsItems || !ViewModel.ShowContent || !IsVisible || _resizing || _moving) return;
        if (FindDescendant<ScrollViewer>(ItemList) is not { } scroll || scroll.ViewportWidth <= 0) return;

        // Everything around the scrolled content (title bar, borders, paddings) keeps its size.
        var around = Root.ActualHeight - scroll.ViewportHeight;
        var wanted = (int)Math.Ceiling((around + Math.Max(scroll.ExtentHeight, EmptyContentHeight)) * _monitorScale) + 1;
        var rect = _host.FitHeight(ViewModel.Id, _rect, wanted);
        if (rect == _rect) return;
        PlaceAt(rect);
        _host.PlacementChanged(ViewModel, rect);
    }

    private const double EmptyContentHeight = 48; // room for the hint and for dropping files

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } found) return found;
        }
        return null;
    }

    // --- rollup --------------------------------------------------------------------------------------

    internal void ToggleCollapsed()
    {
        ViewModel.Collapsed = !ViewModel.Collapsed;
        ViewModel.HoverExpanded = false;
        UpdateCollapseGlyph();
        ApplyBounds();
        _host.ConfigChanged(ViewModel, reassignItems: false);
    }

    private void SetHoverExpanded(bool expanded)
    {
        ViewModel.HoverExpanded = expanded;
        ApplyBounds();
    }

    private void UpdateCollapseGlyph() => CollapseGlyph.Text = ViewModel.Collapsed ? "" : "";

    // --- items ---------------------------------------------------------------------------------------

    private ItemViewModel? ItemAt(DependencyObject? source) =>
        source is null ? null : (FindAncestor<ListBoxItem>(source)?.DataContext as ItemViewModel);

    private void ItemPress(object sender, MouseButtonEventArgs e)
    {
        _itemPressPoint = e.GetPosition(ItemList);
        _pressedItem = ItemAt(e.OriginalSource as DependencyObject);
        if (_pressedItem is null) ItemList.UnselectAll();
        TakeKeyboard();
        _host.SelectionStarted(ViewModel);
    }

    /// <summary>Gives this paddock the keyboard (Del, F2, arrows ...); WndProc keeps it at desktop level.</summary>
    private void TakeKeyboard()
    {
        if (!IsActive) Activate();
        if (!ItemList.IsKeyboardFocusWithin) ItemList.Focus();
    }

    public void ClearSelection()
    {
        if (ItemList.SelectedItems.Count > 0) ItemList.UnselectAll();
    }

    private List<ItemViewModel> Selection => ItemList.SelectedItems.Cast<ItemViewModel>().ToList();

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!ViewModel.IsItems) return;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var selection = Selection;
        var paths = selection.Select(i => i.Path).ToList();
        switch (e.Key)
        {
            case Key.Delete when paths.Count > 0:
                _host.DeleteItems(paths, permanently: shift);
                break;
            case Key.F2 when selection.Count == 1:
                _host.RenameItem(ViewModel, selection[0]);
                break;
            case Key.Enter when selection.Count > 0:
                foreach (var item in selection) _host.OpenItem(ViewModel, item, reveal: ctrl);
                break;
            case Key.A when ctrl:
                ItemList.SelectAll();
                break;
            case Key.C when ctrl && paths.Count > 0:
                FileClipboard.Put(paths, cut: false);
                break;
            case Key.X when ctrl && paths.Count > 0:
                FileClipboard.Put(paths, cut: true);
                break;
            case Key.V when ctrl:
                if (FileClipboard.Get() is { } clip) _host.DropPaths(ViewModel, clip.Paths, null, copy: !clip.Cut);
                break;
            case Key.Escape:
                ItemList.UnselectAll();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void ItemMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressedItem is null) return;
        var delta = e.GetPosition(ItemList) - _itemPressPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var selected = ItemList.SelectedItems.Cast<ItemViewModel>().ToList();
        if (!selected.Contains(_pressedItem)) selected = [_pressedItem];
        _pressedItem = null;

        var paths = selected.Select(i => i.Path).ToArray();
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, paths);
        // Explorer decides the effect for drops outside Paddock (move on same drive, copy elsewhere).
        DragDrop.DoDragDrop(ItemList, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
    }

    private void ItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var item = ItemAt(e.OriginalSource as DependencyObject);
        if (item is null) return;
        _host.OpenItem(ViewModel, item, reveal: Native.CtrlDown);
        e.Handled = true;
    }

    private void ItemRightClick(object sender, MouseButtonEventArgs e)
    {
        var item = ItemAt(e.OriginalSource as DependencyObject);
        if (item is null) return; // empty area → paddock menu (bubbles to Body)
        e.Handled = true;
        TakeKeyboard();
        _host.SelectionStarted(ViewModel);

        if (!ItemList.SelectedItems.Contains(item))
        {
            ItemList.UnselectAll();
            ItemList.SelectedItems.Add(item);
        }
        var selection = ItemList.SelectedItems.Cast<ItemViewModel>().ToList();
        // IContextMenu needs all items from one folder (user and public desktop are different folders).
        var folder = Path.GetDirectoryName(item.Path);
        var paths = selection.Select(i => i.Path).Where(p => string.Equals(Path.GetDirectoryName(p), folder, StringComparison.OrdinalIgnoreCase)).ToList();

        var extra = new List<ShellContextMenu.Command?>
        {
            new(L.T("Im Explorer anzeigen", "Show in Explorer"), () => Shell.RevealInExplorer(item.Path)),
        };
        if (ViewModel.Kind == PaddockKind.Items && !ViewModel.Config.IsCatchAll)
            extra.Add(new ShellContextMenu.Command(L.T("Aus diesem Paddock entfernen", "Remove from this paddock"), () => _host.RemoveFromPaddock(ViewModel, paths)));

        Native.GetCursorPos(out var pt);
        _shellMenu.Show(_hwnd, paths, pt.X, pt.Y, extra);
    }

    // --- drag & drop target --------------------------------------------------------------------------

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DropEffect(e);
        e.Handled = true;
    }

    private DragDropEffects DropEffect(DragEventArgs e)
    {
        if (ViewModel.Kind == PaddockKind.Plugin || !e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
        if (ViewModel.Kind == PaddockKind.Folder && ViewModel.CurrentFolder is null) return DragDropEffects.None;
        var copy = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
        return copy ? DragDropEffects.Copy : DragDropEffects.Move;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DropEffect(e) == DragDropEffects.None || e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        var before = ItemAt(e.OriginalSource as DependencyObject)?.Path;
        if (before is not null && paths.Contains(before, StringComparer.OrdinalIgnoreCase)) before = null;
        _host.DropPaths(ViewModel, paths, before, copy: (e.KeyStates & DragDropKeyStates.ControlKey) != 0);
        e.Handled = true;
    }

    // --- paddock menu ----------------------------------------------------------------------------------

    private void ShowPaddockMenu()
    {
        var vm = ViewModel;
        var menu = new NativeMenu();

        menu.Add(L.T("Umbenennen …", "Rename …"), () =>
        {
            var name = InputDialog.Ask(L.T("Paddock umbenennen", "Rename paddock"), "Name:", vm.Title);
            if (!string.IsNullOrWhiteSpace(name)) { vm.Title = name.Trim(); _host.ConfigChanged(vm, false); }
        });

        menu.Submenu(L.T("Farbe", "Color"), sub =>
        {
            foreach (var (name, color, title, text) in Theme.Presets)
                sub.Add(name, () =>
                {
                    vm.Config.Color = color;
                    vm.Config.TitleColor = title;
                    vm.Config.TextColor = text;
                    _host.PaddockColorsChanged(vm);
                }, isChecked: vm.Config.Color == color && vm.Config.TitleColor == title && vm.Config.TextColor == text);
            sub.Separator().Add(L.T("Eigene Farben …", "Custom colors …"), () => _host.EditPaddockColors(vm));
        });

        if (vm.IsItems)
        {
            menu.Submenu(L.T("Sortieren nach", "Sort by"), sub =>
            {
                foreach (var (mode, label) in new[] { (SortMode.Manual, L.T("Manuell", "Manual")), (SortMode.Name, "Name"), (SortMode.Type, L.T("Typ", "Type")), (SortMode.Modified, L.T("Änderungsdatum", "Date modified")) })
                    sub.Add(label, () => { vm.Config.Sort = mode; _host.ConfigChanged(vm, true); }, isChecked: vm.Config.Sort == mode);
            });

            if (vm.Kind == PaddockKind.Folder)
                menu.Submenu(L.T("Ansicht", "View"), sub =>
                {
                    foreach (var (view, label) in new[] { (PaddockView.Icons, L.T("Symbole", "Icons")), (PaddockView.List, L.T("Liste", "List")) })
                        sub.Add(label, () => { vm.Config.View = view; ApplySettings(); _host.ConfigChanged(vm, true); }, isChecked: vm.Config.View == view);
                });

            if (!vm.ShowAsList) menu.Submenu(L.T($"Symbolgröße ({_host.IconSizeFor(vm)} px)", $"Icon size ({_host.IconSizeFor(vm)} px)"), sub =>
            {
                sub.Add(L.T($"Wie alle Paddocks ({_host.IconSizeDip} px)", $"Same as all paddocks ({_host.IconSizeDip} px)"), () => _host.SetPaddockIconSize(vm, null), isChecked: vm.Config.IconSize is null);
                foreach (var (label, px) in new[] { (L.T("Klein", "Small"), 32), (L.T("Mittel", "Medium"), 48), (L.T("Groß", "Large"), 64), (L.T("Sehr groß", "Very large"), 96), (L.T("Riesig", "Huge"), 128) })
                    sub.Add($"{label} ({px} px)", () => _host.SetPaddockIconSize(vm, px), isChecked: vm.Config.IconSize == px);
                sub.Separator().Add(L.T("Strg + Mausrad ändert stufenlos", "Ctrl + mouse wheel changes it in steps"), () => { }, enabled: false);
            });
        }

        if (vm.IsItems) menu.Add(L.T("Höhe automatisch anpassen", "Adjust height automatically"), ToggleAutoHeight, isChecked: vm.Config.AutoHeight);
        menu.Add(vm.Collapsed ? L.T("Ausklappen", "Unroll") : L.T("Einklappen", "Roll up"), ToggleCollapsed);
        menu.Separator();

        switch (vm.Kind)
        {
            case PaddockKind.Items:
                menu.Add(L.T("Dateitypen automatisch aufnehmen …", "Collect file types automatically …"), () => _host.EditFileTypes(vm));
                menu.Add(L.T("Sammel-Paddock (alles Unsortierte)", "Catch-all paddock (everything unsorted)"), () =>
                {
                    vm.Config.IsCatchAll = !vm.Config.IsCatchAll;
                    _host.ConfigChanged(vm, true);
                }, isChecked: vm.Config.IsCatchAll);
                break;
            case PaddockKind.Folder:
                menu.Add(L.T("Ordner wählen …", "Choose folder …"), () => _host.ChooseFolder(vm));
                if (vm.CurrentFolder is { } current) menu.Add(L.T("Im Explorer öffnen", "Open in Explorer"), () => Shell.Open(current));
                if (vm.CanNavigateUp) menu.Add(L.T("Zum Stammordner", "Back to the root folder"), () => { vm.ResetFolder(); _host.ConfigChanged(vm, true); });
                break;
            case PaddockKind.Plugin:
                menu.Add(L.T("Widget bearbeiten …", "Edit widget …"), () => _host.EditPlugin(vm));
                break;
        }

        menu.Submenu(L.T("Neues Paddock", "New paddock"), sub =>
        {
            sub.Add(L.T("Für Desktop-Elemente", "For desktop items"), () => _host.CreatePaddock(PaddockKind.Items, _rect))
               .Add(L.T("Ordner-Paddock", "Folder paddock"), () => _host.CreatePaddock(PaddockKind.Folder, _rect))
               .Separator();
            foreach (var (id, name) in _host.AvailablePlugins)
                sub.Add($"Widget: {name}", () => _host.CreatePluginPaddock(id, _rect));
            sub.Separator().Add(L.T("Weitere Widgets …", "More widgets …"), () => _host.ShowSettings(plugins: true));
        });
        menu.Separator();
        menu.Add(L.T("Paddock löschen …", "Delete paddock …"), () => _host.DeletePaddock(vm));

        Native.GetCursorPos(out var pt);
        menu.Show(_hwnd, pt.X, pt.Y);
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }
}
