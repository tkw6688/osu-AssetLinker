namespace OsuAssetLinker;

/// <summary>
/// <c>--relink</c> 遇到内容不同的文件时，先把 stable 那份原文件备份到独立目录，
/// 再以 lazer 的当前内容替换。备份目录位于 stable 根目录下，不会被 stable 扫描为铺面/皮肤。
/// </summary>
public sealed class DiffBackup
{
    public const string FolderName = "_AssetLinkerBackup";

    private readonly string stableRoot;
    private readonly string sessionDir;
    private readonly bool dryRun;
    private readonly List<(string Label, string FullPath)> bases = [];

    /// <summary>本次运行的备份目录（<c>&lt;stable-root&gt;\_AssetLinkerBackup\&lt;时间戳&gt;</c>）。</summary>
    public string SessionDirectory => sessionDir;

    public DiffBackup(string stableRoot, string? songsPath, string skinsPath, bool dryRun)
    {
        this.stableRoot = Path.GetFullPath(stableRoot);
        this.dryRun = dryRun;
        sessionDir = AllocateSessionDirectory(this.stableRoot);

        AddBase("stable", this.stableRoot);
        if (songsPath != null) AddBase("Songs", Path.GetFullPath(songsPath));
        AddBase("Skins", Path.GetFullPath(skinsPath));
    }

    /// <summary>复制 <paramref name="destPath"/> 到备份目录并返回备份路径；预览模式只计算路径、不写文件。</summary>
    public string Backup(string destPath)
    {
        string backupPath = ResolveBackupPath(destPath);
        if (dryRun)
            return backupPath;

        string dir = Path.GetDirectoryName(backupPath)!;
        Directory.CreateDirectory(ForIo(dir));
        // 不覆盖已有备份：同一次运行内每个目标只会出现一次，若撞名应报错而不是静默丢掉旧备份
        File.Copy(ForIo(destPath), ForIo(backupPath), overwrite: false);
        return backupPath;
    }

    /// <summary>用于日志展示的相对路径（相对 stable 根目录；在外部目录时带上基准标签）。</summary>
    public string DisplayPath(string destPath)
    {
        string full = Path.GetFullPath(destPath);
        string? rel = TryRelative(stableRoot, full);
        if (rel != null)
            return rel;

        foreach (var (label, root) in bases.OrderByDescending(b => b.FullPath.Length))
        {
            string? fromBase = TryRelative(root, full);
            if (fromBase != null)
                return Path.Combine(label, fromBase);
        }

        return Path.GetFileName(full);
    }

    /// <summary>计算目标文件对应的备份路径；目标不在任何已知 stable 目录内时拒绝备份。</summary>
    public string ResolveBackupPath(string destPath)
    {
        string full = Path.GetFullPath(destPath);
        foreach (var (label, root) in bases.OrderByDescending(b => b.FullPath.Length))
        {
            string? rel = TryRelative(root, full);
            if (rel != null)
                return Path.Combine(sessionDir, label, rel);
        }

        throw new InvalidOperationException($"目标文件不在已知 stable 目录内，无法安全备份: {destPath}");
    }

    private void AddBase(string label, string fullPath)
    {
        if (!bases.Any(b => string.Equals(b.FullPath, fullPath, StringComparison.OrdinalIgnoreCase)))
            bases.Add((label, fullPath));
    }

    private static string? TryRelative(string root, string full)
    {
        string rel = Path.GetRelativePath(root, full);
        if (rel == "." || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || rel.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(rel))
            return null;
        return rel;
    }

    private static string AllocateSessionDirectory(string stableRoot)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string candidate = Path.Combine(stableRoot, FolderName, stamp);
        int suffix = 2;
        while (Directory.Exists(candidate))
            candidate = Path.Combine(stableRoot, FolderName, $"{stamp}-{suffix++}");
        return candidate;
    }

    /// <summary>接近 Windows MAX_PATH 时启用扩展长度路径前缀，避免备份因路径过长而失败。</summary>
    private static string ForIo(string path)
        => OperatingSystem.IsWindows() && path.Length >= 240 ? @"\\?\" + path : path;
}
