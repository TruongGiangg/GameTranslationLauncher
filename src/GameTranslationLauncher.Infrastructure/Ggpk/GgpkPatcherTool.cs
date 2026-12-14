using System.Diagnostics;
using GameTranslationLauncher.Application.Installation;

namespace GameTranslationLauncher.Infrastructure.Ggpk;

/// <summary>
/// Chạy công cụ ngoài <c>poe2-ggpk-cli</c> để đọc, trích và ghi file bên trong Content.ggpk.
/// </summary>
public sealed class GgpkPatcherTool
{
    private const int GameRunningExitCode = 3;
    private readonly string executablePath;

    public GgpkPatcherTool(string executablePath)
    {
        this.executablePath = executablePath;
    }

    /// <summary>Trả về kích thước và SHA-256 (hex thường) của mọi file có đường dẫn bắt đầu bằng một prefix.</summary>
    public async Task<IReadOnlyDictionary<string, (long SizeBytes, string Sha256)>> HashAsync(
        string ggpkPath,
        IReadOnlyCollection<string> prefixes,
        CancellationToken cancellationToken)
    {
        var output = await RunAsync([ggpkPath, "hash", .. prefixes], cancellationToken);
        var result = new Dictionary<string, (long, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length == 3 && long.TryParse(parts[1], out var size))
            {
                result[parts[0]] = (size, parts[2]);
            }
        }

        return result;
    }

    public Task ExtractAsync(
        string ggpkPath,
        string outputDirectory,
        IReadOnlyCollection<string> prefixes,
        CancellationToken cancellationToken) =>
        RunAsync([ggpkPath, "extract", outputDirectory, .. prefixes], cancellationToken);

    /// <summary>
    /// Ghi mọi file trong <paramref name="sourceDirectory"/> (đường dẫn tương đối = đường dẫn trong ggpk).
    /// </summary>
    /// <param name="onFilePatched">Gọi mỗi khi tool báo đã ghi xong một file (dòng "patched ...").</param>
    public Task PatchAsync(string ggpkPath, string sourceDirectory, Action? onFilePatched = null) =>
        // NOTE(ggpk-no-cancel): không hủy giữa lúc tool đang ghi; dừng giữa chừng có thể để index dở dang.
        RunAsync([ggpkPath, "patch", sourceDirectory], CancellationToken.None,
            line => { if (line.StartsWith("patched ", StringComparison.Ordinal)) onFilePatched?.Invoke(); });

    private async Task<string> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        Action<string>? onOutputLine = null)
    {
        if (!File.Exists(executablePath))
        {
            throw new InstallationOperationException(
                InstallationErrorCode.Validation,
                "Launcher thiếu công cụ ghi Content.ggpk (tools/ggpk/poe2-ggpk-cli.exe).");
        }

        var startInfo = new ProcessStartInfo(executablePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new IOException("Không khởi động được công cụ ggpk.");
        var stdout = ReadLinesAsync(process.StandardOutput, onOutputLine);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Chỉ lệnh đọc nhận token; dừng chúng không làm thay đổi ggpk.
            process.Kill(entireProcessTree: true);
            throw;
        }

        var output = await stdout;
        var error = await stderr;
        if (process.ExitCode == GameRunningExitCode)
        {
            throw new InstallationOperationException(
                InstallationErrorCode.FileInUse,
                "Game đang chạy. Hãy tắt game và launcher của game rồi thử lại.");
        }

        if (process.ExitCode != 0)
        {
            var tail = error.Length > 600 ? error[^600..] : error;
            throw new IOException($"Công cụ ggpk lỗi (exit {process.ExitCode} khi chạy '{arguments[1]}'): {tail.Trim()}");
        }

        return output;
    }

    private static async Task<string> ReadLinesAsync(StreamReader reader, Action<string>? onLine)
    {
        var output = new System.Text.StringBuilder();
        while (await reader.ReadLineAsync() is { } line)
        {
            output.Append(line).Append('\n');
            onLine?.Invoke(line);
        }

        return output.ToString();
    }
}
