using Parquet;
using Parquet.Serialization;

namespace WorldArchaeologist.Storage;

public static class ParquetDatasetWriter
{
    public static async Task WriteAsync<TRow>(IReadOnlyList<TRow> rows, string filePath, CancellationToken ct = default)
        where TRow : class
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        if (rows.Count == 0)
        {
            // Write empty marker or zero-row valid Parquet if needed; skip empty partition files cleanly
            if (File.Exists(filePath))
                File.Delete(filePath);
            return;
        }

        var tmpPath = filePath + ".tmp";
        await using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        {
            await ParquetSerializer.SerializeAsync(rows, fs, cancellationToken: ct);
        }

        File.Move(tmpPath, filePath, overwrite: true);
    }
}
