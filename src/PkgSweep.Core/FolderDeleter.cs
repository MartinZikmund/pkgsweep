namespace PkgSweep.Core;

internal static class FolderDeleter
{
    /// <summary>Deletes as much as it can and returns the number of bytes freed.</summary>
    public static long Delete(DirectoryInfo folder)
    {
        var freed = 0L;
        try
        {
            // Deleting a link removes only the link, so never look inside one.
            if (!folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    freed += entry is DirectoryInfo child ? Delete(child) : Delete((FileInfo)entry);
                }
            }

            folder.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Whatever is left stays in the trash for the next run.
        }

        return freed;
    }

    public static void DeleteIfEmpty(string folder)
    {
        try
        {
            Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not empty, or already gone.
        }
    }

    private static long Delete(FileInfo file)
    {
        try
        {
            var size = file.Length;
            if (file.IsReadOnly)
            {
                file.IsReadOnly = false;
            }

            file.Delete();
            return size;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
