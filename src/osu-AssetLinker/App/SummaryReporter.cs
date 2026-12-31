namespace OsuAssetLinker;

/// <summary>同步结束后的汇总输出。</summary>
public static class SummaryReporter
{
    public static void Print(List<SyncStats> stats, bool dryRun)
    {
        Ui.Separator();
        Ui.Info(dryRun ? "  预览完成（未写入任何文件）" : "  同步完成！");

        foreach (var s in stats)
            Console.WriteLine($"  {s.Label}    {s.Summary()}");

        long linked = stats.Sum(f => f.FilesLinked);
        long copied = stats.Sum(f => f.FilesCopied);
        long relinked = stats.Sum(f => f.FilesRelinked);
        long filesFailed = stats.Sum(f => f.FilesFailed);
        long contentDiffer = stats.Sum(f => f.FilesContentDiffer);
        long replaced = stats.Sum(f => f.FilesReplacedWithBackup);

        if (linked + copied + relinked + contentDiffer + replaced + filesFailed > 0)
        {
            Console.WriteLine();
            if (linked > 0) Console.WriteLine(dryRun
                ? $"  将新建硬链接: {linked} 个文件（零额外磁盘占用）"
                : $"  新建硬链接: {linked} 个文件（零额外磁盘占用）");
            if (relinked > 0) Console.WriteLine(dryRun
                ? $"  将替换为硬链接: {relinked} 个文件"
                : $"  替换为硬链接: {relinked} 个文件");
            if (copied > 0) Ui.Warn(dryRun
                ? $"  将复制文件: {copied} 个（硬链接不可用，会占用额外磁盘）"
                : $"  复制文件: {copied} 个（硬链接不可用，占用额外磁盘）");
            if (replaced > 0)
            {
                string? backupDir = stats.Select(s => s.BackupDirectory).FirstOrDefault(d => d != null);
                Ui.Warn(dryRun
                    ? $"  内容不同，将备份并以 lazer 为准替换: {replaced} 个文件（备份目录: {backupDir}）"
                    : $"  已备份并以 lazer 为准替换: {replaced} 个文件（stable 原文件备份到: {backupDir}）");

                var names = stats.SelectMany(s => s.ReplacedFileDisplays).Take(30).ToList();
                foreach (string name in names)
                    Ui.Dim($"    · {name}");
                int remaining = stats.Sum(s => s.ReplacedFileDisplays.Count) - names.Count;
                if (remaining > 0) Ui.Dim($"    … 其余 {remaining} 个文件");
            }
            if (contentDiffer > 0) Ui.Warn(dryRun
                ? $"  内容不同，将不覆盖: {contentDiffer} 个文件（未启用备份，保持原样）"
                : $"  内容不同未覆盖: {contentDiffer} 个文件（未启用备份，保持原样）");
            if (filesFailed > 0) Ui.Error(dryRun
                ? $"  将失败的文件: {filesFailed} 个"
                : $"  失败文件: {filesFailed} 个");
        }

        Ui.Separator();
    }
}
