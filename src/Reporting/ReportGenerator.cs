using System.Diagnostics;
using WorldArchaeologist.Core;
using WorldArchaeologist.Storage;

namespace WorldArchaeologist.Reporting;

public sealed class ReportGenerator
{
    private readonly AnalyticalDatabase _db;
    private readonly string _projectRoot;

    public ReportGenerator(AnalyticalDatabase db, string projectRoot)
    {
        _db = db;
        _projectRoot = projectRoot;
    }

    public async Task GenerateAllReportsAsync(ContentScope primaryScope, string runId, CancellationToken ct = default)
    {
        var pythonExe = Path.Combine(_projectRoot, ".venv", "Scripts", "python.exe");
        var reportScript = Path.Combine(_projectRoot, "analysis", "build_dashboard_and_verification.py");
        if (!File.Exists(reportScript))
        {
            Console.WriteLine($"[report] Report generator script '{reportScript}' not yet present.");
            return;
        }

        var outDir = Path.Combine(_projectRoot, "reports");
        Directory.CreateDirectory(outDir);

        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            Arguments = $"\"{reportScript}\" --parquet-dir \"{_db.ParquetRootDir}\" --reports-dir \"{outDir}\" --scope \"{primaryScope.ToCliSlug()}\" --run-id \"{runId}\"",
            WorkingDirectory = _projectRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start report builder.");
        try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }

        var stdOutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stdErrTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);

        var stdout = await stdOutTask;
        var stderr = await stdErrTask;
        if (!string.IsNullOrWhiteSpace(stdout)) Console.WriteLine(stdout.TrimEnd());
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Report builder exited with code {proc.ExitCode}:\n{stderr}");
    }
}
