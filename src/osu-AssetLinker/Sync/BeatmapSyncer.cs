namespace OsuAssetLinker;

/// <summary>把 lazer 的铺面集同步到 stable 的 Songs 目录。</summary>
public static class BeatmapSyncer
{
    public static SyncStats Run(SyncContext ctx)
    {
        string songsPath = ctx.SongsPath
            ?? throw new InvalidOperationException("铺面同步需要 Songs 目录，但当前同步上下文未配置。");

        var stats = new SyncStats { Label = "铺面" };
        var backup = new DiffBackup(ctx.StableRoot, ctx.SongsPath, ctx.SkinsPath, ctx.DryRun);
        stats.BackupDirectory = backup.SessionDirectory;
        var sets = ctx.Realm.All<BeatmapSetInfo>().Where(s => !s.DeletePending).ToList();
        stats.Total = sets.Count;

        Ui.Info($"共找到 {stats.Total} 个铺面集\n");

        foreach (var set in sets)
        {
            int index = stats.Added + stats.Skipped + stats.Relinked + stats.Failed + 1;

            // 动态计算文件夹名最大长度，确保总路径不超 Windows MAX_PATH (260)
            int longestFileLen = set.Files
                .Where(f => f.File != null)
                .Select(f => PathSanitizer.SanitizeFilePath(f.Filename).Length)
                .DefaultIfEmpty(0)
                .Max();
            // 总路径 = Songs + '\' + folderName + '\' + fileName <= 259
            int maxFolderLen = Math.Clamp(PathLength.MaxPath - songsPath.Length - 1 - longestFileLen - 1, 20, 200);

            string folderName = BeatmapFolderNaming.Build(set, maxFolderLen);
            string destDir = Path.Combine(songsPath, folderName);
            bool alreadyExists = IsAlreadySynced(destDir);

            if (alreadyExists && !ctx.Relink)
            {
                stats.Skipped++;
                continue;
            }

            if (alreadyExists)
            {
                var (result, error) = Relink(ctx, set, destDir, backup, stats);
                // 全是硬链接、无变化时静默跳过，避免每个铺面都刷一行
                if (result.Relinked == 0 && result.ReplacedWithBackup == 0 && result.ContentDiffered == 0
                    && result.Failed == 0 && error == null)
                    continue;

                Ui.Inline($"  [{index}/{stats.Total}] [relink] {Ui.Ellipsis(folderName, 55)}... ");
                if (error != null)
                    Ui.InlineError($"✗ {error}");
                else
                    PrintRelinkResult(result, ctx.DryRun);
                Console.WriteLine();
                foreach (string path in result.ReplacedWithBackupFiles)
                {
                    string display = backup.DisplayPath(path);
                    stats.ReplacedFileDisplays.Add(display);
                    Ui.Dim($"    · {display}");
                }
            }
            else
            {
                Ui.Inline($"  [{index}/{stats.Total}] {Ui.Ellipsis(folderName, 60)}... ");
                Sync(ctx, set, destDir, stats);
                Console.WriteLine();
            }
        }

        return stats;
    }

    /// <summary>正常同步一个铺面集（新增，使用硬链接或复制）。</summary>
    private static void Sync(SyncContext ctx, BeatmapSetInfo set, string destDir, SyncStats stats)
    {
        // 只有本次新建的目录才能在失败时整体清理；
        // 已存在的目录里可能有用户自己的文件，绝不能因为一次失败就删掉。
        bool createdDir = !Directory.Exists(destDir);
        bool canLink = HardLink.LikelySameVolume(ctx.LazerFilesPath, destDir);

        try
        {
            if (!ctx.DryRun)
                Directory.CreateDirectory(destDir);

            var result = FileJobExecutor.Execute(
                FileJobExecutor.FromFiles(set.Files, ctx.LazerFilesPath, destDir),
                FileJobMode.Sync, ctx.DryRun, canLink);
            stats.Add(result);

            if (result.Failed > 0)
            {
                Ui.InlineError($"✗ {result.Failed} 个文件失败");
                if (createdDir && !ctx.DryRun)
                    TryDeleteDirectory(destDir);
                stats.Failed++;
                return;
            }

            Ui.InlineOk(ctx.DryRun ? "✓ 将同步" : "✓");
            stats.Added++;
        }
        catch (Exception ex)
        {
            Ui.InlineError($"✗ {ex.Message}");
            if (createdDir && !ctx.DryRun)
                TryDeleteDirectory(destDir);
            stats.Failed++;
        }
    }

    /// <summary>
    /// --relink：把 stable 中已有的普通文件替换为硬链接。
    /// 路径映射与 <see cref="Sync"/> 完全一致，长文件名不会因为目标已存在而被改名跳过。
    /// </summary>
    private static (FileJobResult Result, string? Error) Relink(
        SyncContext ctx, BeatmapSetInfo set, string destDir, DiffBackup backup, SyncStats stats)
    {
        bool canLink = HardLink.LikelySameVolume(ctx.LazerFilesPath, destDir);

        try
        {
            var result = FileJobExecutor.Execute(
                FileJobExecutor.FromFiles(set.Files, ctx.LazerFilesPath, destDir),
                FileJobMode.Relink, ctx.DryRun, canLink, backup);
            stats.Add(result);

            bool changed = result.Relinked > 0 || result.ReplacedWithBackup > 0;
            if (changed)
                stats.Relinked++;
            else
                stats.Skipped++;

            if (result.Failed > 0)
                stats.Failed++;

            return (result, null);
        }
        catch (Exception ex)
        {
            stats.Failed++;
            return (new FileJobResult(), ex.Message);
        }
    }

    private static void PrintRelinkResult(FileJobResult result, bool dryRun)
    {
        bool printed = false;
        if (result.Relinked > 0)
        {
            Ui.InlineAccent(dryRun
                ? $"✓ 将释放 {result.Relinked} 个文件"
                : $"✓ 释放 {result.Relinked} 个文件");
            printed = true;
        }

        if (result.ReplacedWithBackup > 0)
        {
            if (printed) Ui.Inline("  ");
            Ui.InlineAccent(dryRun
                ? $"✓ 将备份并替换 {result.ReplacedWithBackup} 个文件"
                : $"✓ 备份并替换 {result.ReplacedWithBackup} 个文件");
            printed = true;
        }

        if (result.ContentDiffered > 0)
        {
            if (printed) Ui.Inline("  ");
            Ui.InlineError($"⚠ {result.ContentDiffered} 个文件内容不同，未覆盖");
            printed = true;
        }

        if (result.Failed > 0)
        {
            if (printed) Ui.Inline("  ");
            Ui.InlineError($"({result.Failed} 个文件失败)");
        }
    }

    /// <summary>目录里已经有 .osu 文件即视为同步过。</summary>
    private static bool IsAlreadySynced(string destDir)
        => Directory.Exists(destDir) && Directory.GetFiles(destDir, "*.osu").Length > 0;

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
        catch
        {
            // 清理失败不影响统计
        }
    }
}
