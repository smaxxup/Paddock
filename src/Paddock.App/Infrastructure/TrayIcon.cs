using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Paddock.App.Infrastructure;

/// <summary>Notification-area icon with the main menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _image;

    public ContextMenuStrip Menu { get; } = new() { ShowImageMargin = false, ShowCheckMargin = true };

    public TrayIcon(Action onDoubleClick)
    {
        _image = AppIcon(SystemInformation.SmallIconSize);
        Menu.Opening += (_, _) => ApplyTheme(); // follows a theme switch without restart
        ApplyTheme();
        _icon = new NotifyIcon { Icon = _image, Text = "Paddock", ContextMenuStrip = Menu, Visible = true };
        _icon.DoubleClick += (_, _) => onDoubleClick();
    }

    /// <summary>The application icon (Assets/Paddock.ico) in the size closest to <paramref name="size"/>.</summary>
    public static Icon AppIcon(Size size)
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("Paddock.ico")
                           ?? throw new InvalidOperationException(L.T("Paddock.ico fehlt in den Ressourcen.", "Paddock.ico is missing in the resources."));
        return new Icon(stream, size);
    }

    /// <param name="shortcut">Shown right-aligned like a menu accelerator (e.g. "Ctrl+Alt+F").</param>
    public ToolStripMenuItem Add(string text, Action action, bool isChecked = false, string? shortcut = null)
    {
        var item = new ToolStripMenuItem(text) { Checked = isChecked, ShortcutKeyDisplayString = shortcut, ShowShortcutKeys = shortcut is not null };
        item.Click += (_, _) => action();
        Menu.Items.Add(item);
        return item;
    }

    public void Separator() => Menu.Items.Add(new ToolStripSeparator());

    public ToolStripMenuItem Submenu(string text)
    {
        var item = new ToolStripMenuItem(text);
        Menu.Items.Add(item);
        return item;
    }

    public ToolStripMenuItem AddTo(ToolStripMenuItem parent, string text, Action action, bool isChecked = false)
    {
        var item = new ToolStripMenuItem(text) { Checked = isChecked };
        item.Click += (_, _) => action();
        parent.DropDownItems.Add(item);
        return item;
    }

    public void Notify(string title, string text, ToolTipIcon icon = ToolTipIcon.Info) =>
        _icon.ShowBalloonTip(5000, title, text, icon);

    // --- look -----------------------------------------------------------------------------------------

    private bool? _dark;
    private MenuRenderer? _renderer;

    /// <summary>Applies the light or dark look to the menu and all submenus (call after rebuilding the menu).</summary>
    public void ApplyTheme()
    {
        var dark = Interop.DarkMode.SystemUsesDark;
        if (_dark != dark || _renderer is null)
        {
            _dark = dark;
            _renderer = new MenuRenderer(dark ? MenuPalette.Dark : MenuPalette.Light);
        }
        Style(Menu, _renderer);
    }

    private static void Style(ToolStrip strip, MenuRenderer renderer)
    {
        strip.Renderer = renderer;
        strip.ForeColor = renderer.Palette.Text;
        strip.BackColor = renderer.Palette.Back;
        strip.Padding = new Padding(4, 4, 4, 4);
        foreach (var item in strip.Items.OfType<ToolStripMenuItem>())
        {
            item.Padding = new Padding(4, 3, 4, 3); // roomier rows, closer to Windows 11 menus
            if (!item.HasDropDownItems) continue;
            if (item.DropDown is ToolStripDropDownMenu menu) { menu.ShowImageMargin = false; menu.ShowCheckMargin = true; }
            Style(item.DropDown, renderer);
        }
    }

    internal sealed record MenuPalette(Color Back, Color Text, Color Disabled, Color Hover, Color Border, Color Separator)
    {
        // Close to Windows 11's own context menus.
        public static readonly MenuPalette Dark = new(Color.FromArgb(44, 44, 44), Color.FromArgb(242, 242, 242), Color.FromArgb(120, 120, 120),
            Color.FromArgb(64, 64, 64), Color.FromArgb(68, 68, 68), Color.FromArgb(68, 68, 68));
        public static readonly MenuPalette Light = new(Color.FromArgb(249, 249, 249), Color.FromArgb(26, 26, 26), Color.FromArgb(150, 150, 150),
            Color.FromArgb(234, 234, 234), Color.FromArgb(214, 214, 214), Color.FromArgb(222, 222, 222));
    }

    /// <summary>
    /// Flat menu look: rounded hover highlight in a neutral tint (also for an item whose submenu is open, which the
    /// stock renderer paints in the system highlight blue), text that keeps its colour, and a plain check mark.
    /// </summary>
    private sealed class MenuRenderer(MenuPalette palette) : ToolStripProfessionalRenderer(new Colors(palette))
    {
        public MenuPalette Palette { get; } = palette;

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !(e.Item.Selected || e.Item.Pressed)) return;
            var bounds = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Palette.Hover);
            using var path = Rounded(bounds, 4);
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Palette.Text : Palette.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item?.Enabled == false ? Palette.Disabled : Palette.Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            var s = Math.Min(r.Width, r.Height) * 0.7f;
            float x = r.Left + (r.Width - s) / 2, y = r.Top + (r.Height - s) / 2;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(e.Item.Enabled ? Palette.Text : Palette.Disabled, Math.Max(1.5f, s / 8)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.DrawLines(pen, [new PointF(x + s * 0.1f, y + s * 0.55f), new PointF(x + s * 0.4f, y + s * 0.85f), new PointF(x + s * 0.92f, y + s * 0.18f)]);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Pen(Palette.Separator);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class Colors(MenuPalette p) : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => p.Back;
            public override Color ImageMarginGradientBegin => p.Back;
            public override Color ImageMarginGradientMiddle => p.Back;
            public override Color ImageMarginGradientEnd => p.Back;
            public override Color MenuBorder => p.Border;
            public override Color MenuItemBorder => Color.Transparent;
            public override Color MenuItemSelected => p.Hover;
            public override Color SeparatorDark => p.Separator;
            public override Color SeparatorLight => p.Back;
            public override Color CheckBackground => Color.Transparent;
            public override Color CheckSelectedBackground => Color.Transparent;
            public override Color CheckPressedBackground => Color.Transparent;
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
        Menu.Dispose();
    }
}
