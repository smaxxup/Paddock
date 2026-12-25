using Paddock.Core.Files;

namespace Paddock.Core.Tests;

public sealed class SafeMoveTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("paddock-move-").FullName;

    public void Dispose()
    {
        foreach (var e in new DirectoryInfo(_dir).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)) e.Attributes = FileAttributes.Normal;
        Directory.Delete(_dir, recursive: true);
    }

    private string P(string relative) => Path.Combine(_dir, relative);

    private string File_(string relative, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(P(relative))!);
        File.WriteAllText(P(relative), content);
        return P(relative);
    }

    [Fact]
    public void Move_CreatesTheTargetFolder_ForFilesAndFolders()
    {
        Assert.True(SafeMove.Move(File_("a.txt", "A"), P(@"archive\2026\a.txt")));
        Assert.Equal("A", File.ReadAllText(P(@"archive\2026\a.txt")));
        Assert.False(File.Exists(P("a.txt")));

        File_(@"folder\b.txt", "B");
        Assert.True(SafeMove.Move(P("folder"), P(@"archive\2026\folder")));
        Assert.Equal("B", File.ReadAllText(P(@"archive\2026\folder\b.txt")));
        Assert.False(Directory.Exists(P("folder")));
    }

    [Fact]
    public void AcrossDrives_FolderArrivesComplete_AndSourceIsGone()
    {
        var old = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        var readOnly = File_(@"src\sub\deep\r.txt", "R");
        File.SetLastWriteTimeUtc(readOnly, old);
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        File.SetAttributes(File_(@"src\hidden.txt", "H"), FileAttributes.Hidden);
        Directory.CreateDirectory(P(@"src\empty"));
        Directory.SetLastWriteTimeUtc(P(@"src\sub"), old);
        File.SetAttributes(P("src"), FileAttributes.Directory | FileAttributes.ReadOnly); // like folders with their own icon

        Assert.True(SafeMove.CopyThenDelete(P("src"), P("dst")));

        Assert.False(Directory.Exists(P("src")));
        Assert.Equal("R", File.ReadAllText(P(@"dst\sub\deep\r.txt")));
        Assert.Equal(old, File.GetLastWriteTimeUtc(P(@"dst\sub\deep\r.txt")));
        Assert.Equal(old, Directory.GetLastWriteTimeUtc(P(@"dst\sub")));
        Assert.True(File.GetAttributes(P(@"dst\hidden.txt")).HasFlag(FileAttributes.Hidden));
        Assert.True(File.GetAttributes(P("dst")).HasFlag(FileAttributes.ReadOnly));
        Assert.True(Directory.Exists(P(@"dst\empty")));
    }

    [Fact]
    public void AcrossDrives_File_ReplacesALeftoverPartialCopy()
    {
        File_("dst.txt" + SafeMove.PartialSuffix, "half");
        Assert.True(SafeMove.CopyThenDelete(File_("src.txt", "whole"), P("dst.txt")));
        Assert.Equal("whole", File.ReadAllText(P("dst.txt")));
        Assert.Equal(["dst.txt"], Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void ExistingDestination_IsNeverOverwritten()
    {
        var source = File_("a.txt", "new");
        var target = File_("b.txt", "old");
        Assert.Throws<IOException>(() => SafeMove.Move(source, target));
        Assert.Throws<IOException>(() => SafeMove.CopyThenDelete(source, target));
        Assert.Equal("old", File.ReadAllText(target));
        Assert.Equal("new", File.ReadAllText(source));
    }

    [Fact]
    public void AcrossDrives_FailedCopy_LeavesSourceUntouched_AndNothingBehind()
    {
        File_(@"src\a.txt");
        using (new FileStream(File_(@"src\locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => SafeMove.CopyThenDelete(P("src"), P("dst")));
        Assert.True(File.Exists(P(@"src\a.txt")) && File.Exists(P(@"src\locked.txt")));
        Assert.Equal(["src"], Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void AcrossDrives_FileInUse_StaysInTheSource_AndIsReported()
    {
        File_(@"src\a.txt");
        using (new FileStream(File_(@"src\open.txt", "O"), FileMode.Open, FileAccess.Read, FileShare.Read)) // readable, not deletable
            Assert.False(SafeMove.CopyThenDelete(P("src"), P("dst")));
        Assert.True(File.Exists(P(@"src\open.txt")));
        Assert.False(File.Exists(P(@"src\a.txt")));
        Assert.Equal("O", File.ReadAllText(P(@"dst\open.txt")));
    }
}
