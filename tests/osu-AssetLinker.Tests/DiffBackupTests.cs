namespace OsuAssetLinker.Tests;

public class DiffBackupTests
{
    [Fact]
    public void Backup_UsesStableRootRelativePath()
    {
        using var temp = new TempDirectory();
        string stableRoot = temp.CreateDirectory("stable");
        string dest = temp.WriteFile("stable/Songs/123 Artist - Title/a.osu", "old");
        var backup = new DiffBackup(stableRoot, Path.Combine(stableRoot, "Songs"), Path.Combine(stableRoot, "Skins"), dryRun: false);

        string backupPath = backup.Backup(dest);

        Assert.StartsWith(Path.Combine(stableRoot, DiffBackup.FolderName), backupPath);
        Assert.EndsWith(Path.Combine("Songs", "123 Artist - Title", "a.osu"), backupPath);
        Assert.Equal("old", File.ReadAllText(backupPath));
        Assert.Equal(Path.Combine("Songs", "123 Artist - Title", "a.osu"), backup.DisplayPath(dest));
    }

    [Fact]
    public void Backup_ExternalSongsDirectory_UsesSongsBase()
    {
        using var temp = new TempDirectory();
        string stableRoot = temp.CreateDirectory("stable");
        string externalSongs = temp.CreateDirectory("external-songs");
        string dest = temp.WriteFile("external-songs/123/a.osu", "old");
        var backup = new DiffBackup(stableRoot, externalSongs, Path.Combine(stableRoot, "Skins"), dryRun: false);

        string backupPath = backup.Backup(dest);

        Assert.Equal("old", File.ReadAllText(backupPath));
        Assert.Contains(Path.Combine("Songs", "123", "a.osu"), backupPath);
        Assert.Equal(Path.Combine("Songs", "123", "a.osu"), backup.DisplayPath(dest));
    }

    [Fact]
    public void ResolveBackupPath_OutsideKnownRoots_Throws()
    {
        using var temp = new TempDirectory();
        string stableRoot = temp.CreateDirectory("stable");
        var backup = new DiffBackup(stableRoot, Path.Combine(stableRoot, "Songs"), Path.Combine(stableRoot, "Skins"), dryRun: false);

        Assert.Throws<InvalidOperationException>(() => backup.ResolveBackupPath(temp.Combine("somewhere-else", "a.osu")));
    }

    [Fact]
    public void DryRun_Backup_DoesNotWrite()
    {
        using var temp = new TempDirectory();
        string stableRoot = temp.CreateDirectory("stable");
        string dest = temp.WriteFile("stable/Skins/test/skin.ini", "old");
        var backup = new DiffBackup(stableRoot, Path.Combine(stableRoot, "Songs"), Path.Combine(stableRoot, "Skins"), dryRun: true);

        string backupPath = backup.Backup(dest);

        Assert.False(File.Exists(backupPath));
        Assert.False(Directory.Exists(backup.SessionDirectory));
    }
}
