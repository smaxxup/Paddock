using System.Collections.ObjectModel;
using System.Windows;

namespace Paddock.Widgets;

public partial class HomelabEditorWindow : Window
{
    private readonly ObservableCollection<ProbeTarget> _targets;

    public HomelabConfig? Result { get; private set; }

    public HomelabEditorWindow(HomelabConfig config)
    {
        InitializeComponent();
        KindColumn.ItemsSource = Enum.GetValues<ProbeKind>();
        ShowStats.IsChecked = config.ShowSystemStats;
        Interval.Text = config.ProbeIntervalSeconds.ToString();
        Notes.Text = config.Notes;
        // Edit copies so "Abbrechen" really discards everything.
        _targets = new ObservableCollection<ProbeTarget>(config.Targets.Select(t => new ProbeTarget
        {
            Name = t.Name, Kind = t.Kind, Address = t.Address, TimeoutMs = t.TimeoutMs,
        }));
        Targets.ItemsSource = _targets;
        Save.Click += (_, _) => OnSave();
    }

    private void OnSave()
    {
        Targets.CommitEdit();
        if (!int.TryParse(Interval.Text, out var interval) || interval < 5)
        {
            MessageBox.Show(this, L.T("Das Prüfintervall muss mindestens 5 Sekunden betragen.", "The check interval must be at least 5 seconds."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Result = new HomelabConfig
        {
            ShowSystemStats = ShowStats.IsChecked == true,
            ProbeIntervalSeconds = interval,
            Notes = Notes.Text,
            Targets = _targets.Where(t => !string.IsNullOrWhiteSpace(t.Address)).ToList(),
        };
        DialogResult = true;
    }
}
