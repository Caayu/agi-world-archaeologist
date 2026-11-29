using System.Diagnostics;
using WorldArchaeologist.Core;
using WorldArchaeologist.Storage;

namespace WorldArchaeologist.Analysis;

public sealed class AnalysisEngine
{
    private readonly AnalyticalDatabase _db;
    private readonly string _projectRoot;

    public AnalysisEngine(AnalyticalDatabase db, string projectRoot)
    {
        _db = db;
        _projectRoot = projectRoot;
    }

    public async Task RunDomainAsync(string domain, ContentScope scope, string runId, CancellationToken ct = default)
    {
        var pythonExe = Path.Combine(_projectRoot, ".venv", "Scripts", "python.exe");
        if (!File.Exists(pythonExe))
            pythonExe = "python";

        var runnerScript = Path.Combine(_projectRoot, "analysis", "run_analysis.py");
        if (!File.Exists(runnerScript))
        {
            Console.WriteLine($"[analysis] Domain '{domain}' queued; Python scientific runner '{runnerScript}' not yet generated.");
            return;
        }

        // Close or flush connection before Python opens DuckDB read-write, or run Python read-only over Parquet + write JSON/Parquet results!
        var outJsonDir = Path.Combine(_projectRoot, "reports", "artifacts");
        Directory.CreateDirectory(outJsonDir);

        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            Arguments = $"\"{runnerScript}\" --parquet-dir \"{_db.ParquetRootDir}\" --out-dir \"{outJsonDir}\" --domain \"{domain}\" --scope \"{scope.ToCliSlug()}\" --run-id \"{runId}\"",
            WorkingDirectory = _projectRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start Python analysis runner.");
        try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }

        var stdOutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stdErrTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);

        var stdout = await stdOutTask;
        var stderr = await stdErrTask;
        if (!string.IsNullOrWhiteSpace(stdout)) Console.WriteLine(stdout.TrimEnd());
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Analysis script exited with code {proc.ExitCode}:\n{stderr}");
    }
}
