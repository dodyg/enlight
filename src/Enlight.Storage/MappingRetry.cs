using Microsoft.Data.Sqlite;

namespace Enlight.Storage;

public sealed partial class Project
{
    // Windows can briefly retain the dead process's file handles and WAL mapping.
    private static FileStream Lock(string folder, bool create)
    {
        var path = Path.Combine(folder, "writer.lock");
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path, create ? FileMode.CreateNew : FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException e) when (!create && (e.HResult & 0xffff) == 32 &&
                                        waited.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(25);
            }
        }
    }

    private static T WhileMappingLingers<T>(Func<T> work)
    {
        const int cannotTruncate = 1546; // SQLITE_IOERR_TRUNCATE
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return work();
            }
            catch (SqliteException error)
                when (error.SqliteExtendedErrorCode == cannotTruncate && waited.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(25);
            }
        }
    }
}
