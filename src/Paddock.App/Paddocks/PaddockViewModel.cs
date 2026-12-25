using System.Collections.ObjectModel;
using System.Windows.Media;
using Paddock.App.Infrastructure;
using Paddock.Core.Model;
using Paddock.Core.Theming;

namespace Paddock.App.Paddocks;

public sealed class PaddockViewModel : Observable
{
    private bool _hoverExpanded;
    private string? _currentFolder;
    private readonly Stack<string> _history = new();

    public PaddockConfig Config { get; }
    public ObservableCollection<ItemViewModel> Items { get; } = [];
    private System.Windows.FrameworkElement? _pluginView;
    private ResolvedTheme _globalTheme;

    public PaddockViewModel(PaddockConfig config, ResolvedTheme globalTheme)
    {
        Config = config;
        _globalTheme = globalTheme;
        if (config.Kind == PaddockKind.Folder) _currentFolder = ExpandedFolderPath;
    }

    public string Id => Config.Id;
    public PaddockKind Kind => Config.Kind;
    public bool IsItems => Kind is PaddockKind.Items or PaddockKind.Folder;
    public bool IsPlugin => Kind == PaddockKind.Plugin;

    /// <summary>Rows with date and size instead of icons; only folder paddocks offer it.</summary>
    public bool ShowAsList => Kind == PaddockKind.Folder && Config.View == PaddockView.List;

    /// <summary>The live plugin widget of a plugin paddock (owned by AppController).</summary>
    public Paddock.Plugins.IWidget? Widget { get; private set; }

    public System.Windows.FrameworkElement? PluginView { get => _pluginView; private set => Set(ref _pluginView, value); }

    public void AttachWidget(Paddock.Plugins.IWidget? widget, System.Windows.FrameworkElement? fallbackView = null)
    {
        Widget?.Dispose();
        Widget = widget;
        PluginView = widget?.View ?? fallbackView;
    }

    public string Title
    {
        get => Config.Title;
        set { Config.Title = value; Raise(); Raise(nameof(HeaderText)); }
    }

    /// <summary>Title plus, for folder paddocks that navigated into a subfolder, the relative path.</summary>
    public string HeaderText
    {
        get
        {
            if (Kind != PaddockKind.Folder || CurrentFolder is null || ExpandedFolderPath is null) return Title;
            var rel = Path.GetRelativePath(ExpandedFolderPath, CurrentFolder);
            return rel == "." ? Title : $"{Title} › {rel.Replace(Path.DirectorySeparatorChar, '›')}";
        }
    }

    public bool Collapsed
    {
        get => Config.Collapsed;
        set { Config.Collapsed = value; Raise(); Raise(nameof(ShowContent)); }
    }

    /// <summary>Temporarily open while the mouse is over a rolled-up paddock.</summary>
    public bool HoverExpanded
    {
        get => _hoverExpanded;
        set { if (Set(ref _hoverExpanded, value)) Raise(nameof(ShowContent)); }
    }

    public bool ShowContent => !Collapsed || HoverExpanded;

    /// <summary>Global theme with this paddock's own colours applied.</summary>
    public ResolvedTheme EffectiveTheme => ThemeResolver.ForPaddock(_globalTheme, Config);

    public Brush Background => Theme.Brush(ThemeResolver.Clickable(EffectiveTheme.Background), "#B0202020");
    public Brush TitleBackground => Theme.Brush(ThemeResolver.Clickable(EffectiveTheme.TitleBackground), "#D0181818");
    public Brush Foreground => Theme.Brush(EffectiveTheme.Foreground, "#FFF2F2F2");
    public Brush Accent => Theme.Brush(EffectiveTheme.Accent, "#FF4CC2FF");
    public double CornerRadiusValue => EffectiveTheme.CornerRadius;

    // Tints derived from text/accent colour, so hover and controls work on light and dark paddocks alike.
    public Brush Hover => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Foreground, 0x22), "#22FFFFFF");
    public Brush Pressed => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Accent, 0x55), "#554CC2FF");
    public Brush Selection => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Accent, 0x48), "#484CC2FF");
    public Brush ControlBackground => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Foreground, 0x1C), "#1CFFFFFF");
    public Brush ControlBorder => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Foreground, 0x38), "#38FFFFFF");
    public Brush FrameBorder => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Foreground, 0x26), "#26FFFFFF");
    public Brush Muted => Theme.Brush(ThemeResolver.WithAlpha(EffectiveTheme.Foreground, 0x99), "#99FFFFFF");
    public bool IsDarkTheme => EffectiveTheme.IsDark;

    /// <summary>Label shadow: dark behind light text, light behind dark text (keeps labels crisp on any background).</summary>
    public Color LabelShadow => IsLightText ? Colors.Black : Colors.White;

    private bool IsLightText => Theme.ParseColor(EffectiveTheme.Foreground) is { } c && (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 128;

    public void ApplyTheme(ResolvedTheme globalTheme)
    {
        _globalTheme = globalTheme;
        ColorChanged();
    }

    /// <summary>Re-reads all colours (global theme or this paddock's own colours changed).</summary>
    public void ColorChanged()
    {
        foreach (var name in new[] { nameof(Background), nameof(TitleBackground), nameof(Foreground), nameof(Accent), nameof(CornerRadiusValue),
                     nameof(Hover), nameof(Pressed), nameof(Selection), nameof(ControlBackground), nameof(ControlBorder), nameof(FrameBorder),
                     nameof(Muted), nameof(IsDarkTheme), nameof(LabelShadow) })
            Raise(name);
    }

    // --- folder navigation ------------------------------------------------------------------
    public string? ExpandedFolderPath =>
        string.IsNullOrWhiteSpace(Config.FolderPath) ? null : Core.PathExpander.Expand(Config.FolderPath);

    public string? CurrentFolder
    {
        get => _currentFolder;
        private set { if (Set(ref _currentFolder, value)) { Raise(nameof(HeaderText)); Raise(nameof(CanNavigateUp)); } }
    }

    public bool CanNavigateUp => _history.Count > 0;

    public void NavigateInto(string folder)
    {
        if (CurrentFolder is not null) _history.Push(CurrentFolder);
        CurrentFolder = folder;
    }

    public void NavigateUp()
    {
        if (_history.Count > 0) CurrentFolder = _history.Pop();
    }

    public void ResetFolder()
    {
        _history.Clear();
        CurrentFolder = ExpandedFolderPath;
        Raise(nameof(CanNavigateUp));
    }

    public void SetItems(IEnumerable<DesktopItem> items, int iconSize)
    {
        var list = items.ToList();
        // Keep existing view models (and their loaded icons) when nothing about an item changed.
        var existing = Items.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        var next = list.Select(i => existing.TryGetValue(i.Path, out var vm) && vm.Item == i && vm.IconPixelSize == iconSize ? vm : new ItemViewModel(i, iconSize)).ToList();
        if (next.SequenceEqual(Items)) return;

        // Apply as a minimal diff instead of Clear/Add, so the ListBox keeps selection and scroll position.
        var keep = new HashSet<ItemViewModel>(next);
        for (var i = Items.Count - 1; i >= 0; i--)
            if (!keep.Contains(Items[i])) Items.RemoveAt(i);
        for (var i = 0; i < next.Count; i++)
        {
            if (i < Items.Count && ReferenceEquals(Items[i], next[i])) continue;
            var at = Items.IndexOf(next[i]);
            if (at >= 0) Items.Move(at, i);
            else Items.Insert(i, next[i]);
        }
    }
}
