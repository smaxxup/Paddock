namespace Paddock.Core.Layout;

/// <summary>Decides whether a mouse position is on the bare desktop, from the window found under it.</summary>
public static class DesktopHitTest
{
    /// <param name="isKnownDesktopWindow">The window under the mouse is the desktop's host, view or list.</param>
    /// <param name="rootClass">Class of its top-level window.</param>
    /// <param name="rootInShellProcess">That top-level window belongs to the Explorer process hosting the desktop.</param>
    /// <remarks>
    /// The top-level window decides, never the class of the window under the mouse: file dialogs and many programs
    /// contain the same SysListView32 / SHELLDLL_DefView as the desktop. Progman and WorkerW only count as top-level
    /// windows of Explorer; other WorkerW windows exist, e.g. inside File Explorer windows.
    /// </remarks>
    public static bool IsDesktop(bool isKnownDesktopWindow, string rootClass, bool rootInShellProcess) =>
        isKnownDesktopWindow || (rootInShellProcess && rootClass is "Progman" or "WorkerW");
}
