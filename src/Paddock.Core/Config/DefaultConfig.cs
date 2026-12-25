using Paddock.Core.Model;

namespace Paddock.Core.Config;

/// <summary>First-run layout: a few sensible paddocks and rules that only sort visually (no file moves).</summary>
public static class DefaultConfig
{
    public static AppConfig Create()
    {
        var programs = new PaddockConfig { Title = L.T("Programme", "Programs"), Sort = SortMode.Name, DefaultPlacement = new("", 0.01, 0.02, 0.24, 0.30) };
        var documents = new PaddockConfig { Title = L.T("Dokumente", "Documents"), Sort = SortMode.Modified, DefaultPlacement = new("", 0.01, 0.34, 0.24, 0.30) };
        var desktop = new PaddockConfig { Title = "Desktop", IsCatchAll = true, DefaultPlacement = new("", 0.01, 0.66, 0.24, 0.32) };
        var downloads = new PaddockConfig
        {
            Title = "Downloads",
            Kind = PaddockKind.Folder,
            FolderPath = "{Downloads}",
            Sort = SortMode.Modified,
            DefaultPlacement = new("", 0.75, 0.02, 0.24, 0.40),
        };
        return new AppConfig
        {
            Paddocks = [programs, documents, desktop, downloads],
            Rules =
            [
                new RuleConfig
                {
                    Name = L.T("Verknüpfungen → Programme", "Shortcuts → Programs"),
                    Conditions = [new(ConditionField.Kind, ConditionOp.Equals, nameof(ItemKind.Shortcut))],
                    TargetPaddockId = programs.Id,
                },
                new RuleConfig
                {
                    Name = L.T("Dokumente", "Documents"),
                    Conditions = [new(ConditionField.Extension, ConditionOp.In, ".pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx,.txt,.md,.odt,.ods")],
                    TargetPaddockId = documents.Id,
                },
                new RuleConfig
                {
                    Name = L.T("Alte Downloads archivieren", "Archive old downloads"),
                    Enabled = false, // opt-in: this one moves real files
                    Action = RuleAction.MoveToFolder,
                    SourceFolder = "{Downloads}",
                    TargetFolder = L.T("{Downloads}\\_Archiv\\{yyyy}-{MM}", "{Downloads}\\_Archive\\{yyyy}-{MM}"),
                    // The _Archiv folder itself is skipped by RuleEngine.PreviewMoves (target lies inside it).
                    Conditions = [new(ConditionField.AgeDays, ConditionOp.GreaterThan, "30")],
                },
            ],
        };
    }
}
