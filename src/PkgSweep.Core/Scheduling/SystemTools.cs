using System.ComponentModel;
using System.Diagnostics;

namespace PkgSweep.Core.Scheduling;

public sealed record ProcessResult(int ExitCode, string Output = "", string Error = "");

/// <summary>Runs a program and waits for it.</summary>
public delegate ProcessResult ProcessRunner(string file, params string[] arguments);

/// <summary>Runs programs that come with the system.</summary>
public static class SystemTools
{
    /// <summary>The exit code shells use for a missing program.</summary>
    public const int NotFound = 127;

    public static ProcessResult Run(string file, params string[] arguments)
    {
        if (Find(file, Environment.GetEnvironmentVariable("PATH")) is not { } path)
        {
            return new(NotFound, Error: $"{file} isn't installed.");
        }

        ProcessStartInfo start = new(path, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.Environment["LC_ALL"] = "C";
        try
        {
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return new(process.ExitCode, output, error.Result);
        }
        catch (Win32Exception e)
        {
            throw new IOException($"Couldn't run {path}: {e.Message}", e);
        }
    }

    /// <summary>Unlike Process.Start, never picks a program from the current folder.</summary>
    internal static string? Find(string file, string? searchPath)
    {
        if (OperatingSystem.IsWindows())
        {
            var tool = Path.Combine(Environment.SystemDirectory, file + ".exe");
            return File.Exists(tool) ? tool : null;
        }

        return (searchPath ?? "").Split(Path.PathSeparator).Where(Path.IsPathRooted).Select(folder => Path.Combine(folder, file)).FirstOrDefault(File.Exists);
    }

    internal static ProcessResult RunOrThrow(this ProcessRunner run, string file, params string[] arguments)
    {
        var result = run(file, arguments);
        return result.ExitCode == 0
            ? result
            : throw new IOException($"{file} failed with exit code {result.ExitCode}: {(result.Error.Length > 0 ? result.Error : result.Output).Trim()}");
    }
}
