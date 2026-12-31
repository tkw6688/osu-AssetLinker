namespace OsuAssetLinker;

/// <summary>一批文件任务的执行结果。</summary>
public sealed class FileJobResult
{
    public long Linked { get; set; }
    public long Copied { get; set; }
    public long Relinked { get; set; }
    public long ContentDiffered { get; set; }
    public long ReplacedWithBackup { get; set; }
    public long Failed { get; set; }

    /// <summary>已备份并替换的 stable 文件路径（用于输出具体文件名）。</summary>
    public List<string> ReplacedWithBackupFiles { get; } = [];
}

/// <summary>
/// 统一执行文件任务：处理源文件缺失、目标是否已存在，逐个链接/复制并计数。
/// 铺面与皮肤共用，保证两类内容的失败统计与 relink 语义一致。
/// </summary>
public static class FileJobExecutor
{
    /// <summary>
    /// 执行一批文件任务。<paramref name="dryRun"/> 为 true 时只统计「将会发生什么」，
    /// 不创建目录、不写文件；<paramref name="canHardLink"/> 用于预览时估算链接还是复制。
    /// </summary>
    public static FileJobResult Execute(
        IEnumerable<FileJob> jobs,
        FileJobMode mode,
        bool dryRun = false,
        bool canHardLink = true,
        DiffBackup? backup = null)
    {
        bool relink = mode == FileJobMode.Relink;
        var result = new FileJobResult();

        foreach (var job in jobs)
        {
            if (!File.Exists(job.SourcePath))
            {
                // relink 只是优化已有文件；源文件不在了就跳过。新建时缺失则记为失败。
                if (!relink)
                    result.Failed++;
                continue;
            }

            // relink 不补充缺失文件：stable 里没有该文件就保持原样。
            if (relink && !File.Exists(job.DestPath))
                continue;

            try
            {
                if (dryRun)
                {
                    Predict(job, relink, canHardLink, backup, result);
                    continue;
                }

                if (!relink)
                    Directory.CreateDirectory(Path.GetDirectoryName(job.DestPath)!);

                switch (FileSync.LinkOne(job.SourcePath, job.DestPath, relink, backup))
                {
                    case FileSync.Outcome.Linked:
                        result.Linked++;
                        break;
                    case FileSync.Outcome.Copied:
                        result.Copied++;
                        break;
                    case FileSync.Outcome.Relinked:
                        result.Relinked++;
                        break;
                    case FileSync.Outcome.ContentDiffers:
                        result.ContentDiffered++;
                        break;
                    case FileSync.Outcome.ReplacedWithBackup:
                        result.ReplacedWithBackup++;
                        result.ReplacedWithBackupFiles.Add(job.DestPath);
                        break;
                }
            }
            catch
            {
                result.Failed++;
            }
        }

        return result;
    }

    /// <summary>
    /// 预览单个文件的结果：只做只读判断（存在性、链接数、内容比对）。
    /// 假定硬链接可用时按 Linked 计，否则按 Copied 计。
    /// </summary>
    private static void Predict(FileJob job, bool relink, bool canHardLink, DiffBackup? backup, FileJobResult result)
    {
        if (relink)
        {
            // 已经是硬链接，无需处理
            if (HardLink.GetLinkCount(job.DestPath) > 1)
                return;

            if (FileSync.ContentEquals(job.SourcePath, job.DestPath))
                result.Relinked++;
            else if (backup is null)
                result.ContentDiffered++;
            else
            {
                result.ReplacedWithBackup++;
                result.ReplacedWithBackupFiles.Add(job.DestPath);
            }

            return;
        }

        if (File.Exists(job.DestPath))
            return;

        if (canHardLink)
            result.Linked++;
        else
            result.Copied++;
    }

    /// <summary>
    /// 把 Realm 里的文件列表转换为任务列表。顺序与 <c>Files</c> 一致，
    /// 使 <see cref="DestPathResolver"/> 在新建和 relink 时得到相同的路径映射。
    /// </summary>
    public static List<FileJob> FromFiles(IEnumerable<RealmNamedFileUsage> files, string lazerFilesPath, string destDir)
    {
        var resolver = new DestPathResolver();
        var jobs = new List<FileJob>();

        foreach (var namedFile in files)
        {
            if (namedFile.File is null) continue;

            string sourcePath = LazerFileStore.ResolvePath(lazerFilesPath, namedFile.File.Hash);
            string destPath = resolver.Resolve(destDir, namedFile.Filename);
            jobs.Add(new FileJob(sourcePath, destPath));
        }

        return jobs;
    }
}
