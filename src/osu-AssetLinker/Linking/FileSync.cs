using System.Security.Cryptography;

namespace OsuAssetLinker;

/// <summary>把 lazer 文件仓库里的单个文件同步到 stable 目录。</summary>
public static class FileSync
{
    public enum Outcome
    {
        /// <summary>新建了硬链接。</summary>
        Linked,

        /// <summary>硬链接不可用，退化为复制。</summary>
        Copied,

        /// <summary>目标已存在且无需处理。</summary>
        Skipped,

        /// <summary>--relink：把普通文件替换成了硬链接。</summary>
        Relinked,

        /// <summary>--relink：两边内容不同，且未提供备份，为避免覆盖已跳过。</summary>
        ContentDiffers,

        /// <summary>--relink：两边内容不同，已先备份 stable 原文件，再以 lazer 内容替换。</summary>
        ReplacedWithBackup,
    }

    /// <summary>
    /// 建立 <paramref name="dest"/> → <paramref name="src"/> 的硬链接。
    /// 已存在时默认跳过；<paramref name="relink"/> 为 true 时把普通文件替换为硬链接。
    /// 内容不同且提供了 <paramref name="backup"/> 时，先备份 stable 原文件，再以 lazer 为准替换
    /// （lazer 编辑文件会生成新的哈希文件，stable 的硬链接会留在旧内容上）。
    /// </summary>
    public static Outcome LinkOne(string src, string dest, bool relink, DiffBackup? backup = null)
    {
        if (!File.Exists(dest))
            return HardLink.TryCreate(dest, src) ? Outcome.Linked : Copy(src, dest);

        if (!relink)
            return Outcome.Skipped;

        // 链接数 > 1 说明已经是硬链接，无需处理
        if (HardLink.GetLinkCount(dest) > 1)
            return Outcome.Skipped;

        if (!ContentEquals(src, dest))
        {
            // 没有备份策略时保持原样，避免直接覆盖用户可能改过的文件
            if (backup is null)
                return Outcome.ContentDiffers;

            // 备份失败会抛异常，绝不覆盖目标文件
            backup.Backup(dest);
            ReplaceWithLink(src, dest);
            return Outcome.ReplacedWithBackup;
        }

        // 替换：先建临时链接，再原子地覆盖目标。中途失败时目标文件仍然存在。
        return ReplaceWithLink(src, dest);
    }

    /// <summary>
    /// 在同一个目录里建立临时硬链接（或复制），成功后再覆盖目标。
    /// 目标只会在替换成功的那一刻被替换，不会出现「先删掉、链接又没建成」的空洞。
    /// </summary>
    private static Outcome ReplaceWithLink(string src, string dest)
    {
        string dir = Path.GetDirectoryName(dest)!;
        string temp = Path.Combine(dir, "~al" + Guid.NewGuid().ToString("N")[..8] + ".tmp");

        try
        {
            if (HardLink.TryCreate(temp, src))
            {
                File.Move(temp, dest, overwrite: true);
                return Outcome.Relinked;
            }

            // 硬链接不可用（例如跨卷）：先复制到临时文件，再覆盖目标
            File.Copy(src, temp, overwrite: true);
            File.Move(temp, dest, overwrite: true);
            return Outcome.Copied;
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
            catch
            {
                // 清理失败不掩盖原始异常
            }

            throw;
        }
    }

    /// <summary>比较两个文件内容是否一致（先比长度，再比 SHA-256）。</summary>
    public static bool ContentEquals(string pathA, string pathB)
    {
        if (new FileInfo(pathA).Length != new FileInfo(pathB).Length)
            return false;

        using var a = File.OpenRead(pathA);
        using var b = File.OpenRead(pathB);
        return SHA256.HashData(a).SequenceEqual(SHA256.HashData(b));
    }

    public static void Record(Outcome outcome, SyncStats stats)
    {
        switch (outcome)
        {
            case Outcome.Linked:
                stats.FilesLinked++;
                break;
            case Outcome.Copied:
                stats.FilesCopied++;
                break;
            case Outcome.Relinked:
                stats.FilesRelinked++;
                break;
            case Outcome.ContentDiffers:
                stats.FilesContentDiffer++;
                break;
            case Outcome.ReplacedWithBackup:
                stats.FilesReplacedWithBackup++;
                break;
        }
    }

    private static Outcome Copy(string src, string dest)
    {
        File.Copy(src, dest);
        return Outcome.Copied;
    }
}
