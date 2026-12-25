using Paddock.App.Dialogs;
using Paddock.App.Infrastructure;
using Paddock.Core.Import;
using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.App;

/// <summary>Taking over the layout of another desktop organizer.</summary>
internal sealed partial class AppController
{
    private void ImportFromOrganizer()
    {
        var dialog = new OrganizerImportWindow(OrganizerSource.FindCurrent());
        if (dialog.ShowDialog() != true || dialog.Layout is not { } layout || dialog.SelectedBoxes.Count == 0) return;

        SaveNow();
        var snapshot = _store.CreateSnapshot(_config, L.T("vor Import", "before import"));
        var imported = OrganizerImport.ToPaddocks(layout, dialog.SelectedBoxes, _monitors, path => File.Exists(path) || Directory.Exists(path));

        if (dialog.ReplaceExisting)
            _config.Paddocks.RemoveAll(f => f.Kind is PaddockKind.Items or PaddockKind.Folder);

        // An item belongs to one paddock: the imported assignment wins over an existing one.
        var takenOver = imported.SelectMany(i => i.Config.Items).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var paddock in _config.Paddocks) paddock.Items.RemoveAll(takenOver.Contains);

        var description = MonitorSignature.Describe(_monitors);
        // Paddocks show labels under the icons, so flat boxes grow; boxes below then move down to keep their order.
        var fitted = OrganizerImport.Separate(imported.Select(i =>
        {
            var monitor = LayoutResolver.MonitorAt(i.Rect.CenterX, i.Rect.CenterY, _monitors);
            var items = i.Config.Kind == PaddockKind.Items ? i.Config.Items.Count : 1; // folder paddocks: at least one row
            return OrganizerImport.FitHeight(i.Rect, items, IconSizeDip, monitor.DpiScale, UsableArea(monitor).Height);
        }).ToList(), gap: 8);
        for (var n = 0; n < imported.Count; n++)
        {
            var config = imported[n].Config;
            var monitor = LayoutResolver.MonitorAt(fitted[n].CenterX, fitted[n].CenterY, _monitors);
            var placed = LayoutResolver.ClampInto(fitted[n], UsableArea(monitor), monitor.DpiScale);
            _config.Paddocks.Add(config);
            LayoutResolver.Store(_config, _signature, config.Id, LayoutResolver.FromPixels(placed, _monitors), description);
            AddToActiveProfile(config.Id);
        }
        BuildWindows();
        ApplyVisibility();
        SaveSoon();
        BuildTray();

        var skipped = imported.Sum(i => i.SkippedItems);
        Log.Info(L.T($"Import: {imported.Count} Paddocks, {takenOver.Count} Symbole, {skipped} nicht mehr vorhanden. Snapshot: {Path.GetFileName(snapshot)}",
            $"Import: {imported.Count} paddocks, {takenOver.Count} icons, {skipped} no longer present. Snapshot: {Path.GetFileName(snapshot)}"));
        _tray?.Notify(L.T("Anordnung importiert", "Layout imported"),
            L.T($"{imported.Count} Paddock(s) mit {takenOver.Count} Symbol(en) übernommen",
                $"{imported.Count} paddock(s) with {takenOver.Count} icon(s) imported") +
            (skipped > 0 ? L.T($"; {skipped} Symbol(e) gibt es nicht mehr.", $"; {skipped} icon(s) no longer exist.") : ".") +
            (OrganizerSource.IsRunning() ? L.T("\nDer andere Organizer läuft noch – bitte beenden.", "\nThe other organizer is still running – please quit it.") : ""));
    }

    /// <summary>On the very first start, point out that an existing layout can be taken over.</summary>
    private void OfferImportOnFirstRun()
    {
        if (OrganizerSource.FindCurrent() is not { } found) return;
        _tray?.Notify(L.T("Anderer Desktop-Organizer gefunden", "Another desktop organizer found"),
            L.T($"{found.Layout.Boxes.Count} Boxen auf diesem PC. Übernehmen: Tray-Menü → Sicherung → Aus anderem Organizer importieren …",
                $"{found.Layout.Boxes.Count} boxes on this PC. To import them: tray menu → Backup → Import from another organizer …"));
    }
}
