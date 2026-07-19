using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ExtractNow.Services
{
    public sealed class Extractor
    {
    private readonly SettingsService _settings;
        private static readonly Regex PercentRegex = new Regex(@"\b(\d{1,3})%\b", RegexOptions.Compiled);

        public Extractor(SettingsService settings)
        {
            _settings = settings;
        }

        public record Result(bool Success, string? ErrorMessage, bool IsPasswordProtected = false);

        public async Task<Result> ExtractAsync(
            string archivePath,
            string outputDir,
            IProgress<int>? progress,
            IProgress<string>? log,
            CancellationToken ct,
            string? password = null)
        {
            // Resolve 7-Zip location: prefer explicit user setting or app-local 7zip folder.
            // If not found, attempt to locate 7z.exe on PATH (system-installed). Only
            // fall back to the GUI 7zG.exe as a last resort because it may show its own
            // modal password prompt which the app cannot intercept.
            string baseDir = AppContext.BaseDirectory;
            string folder = !string.IsNullOrWhiteSpace(_settings.SevenZipPath) ? _settings.SevenZipPath! : Path.Combine(baseDir, "7zip");
            string sevenZip = Path.Combine(folder, "7z.exe");
            if (!File.Exists(sevenZip))
            {
                // Try to locate 7z.exe on PATH using 'where'
                try
                {
                    var where = new ProcessStartInfo
                    {
                        FileName = "where",
                        Arguments = "7z.exe",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var whereProc = Process.Start(where);
                    if (whereProc != null)
                    {
                        string? output = whereProc.StandardOutput.ReadLine();
                        whereProc.WaitForExit(1000);
                        if (!string.IsNullOrWhiteSpace(output) && File.Exists(output))
                        {
                            sevenZip = output.Trim();
                        }
                    }
                }
                catch { }

                // If still not resolved, consider GUI 7zG.exe in the folder as a last resort
                if (!File.Exists(sevenZip))
                {
                    string sevenZipGui = Path.Combine(folder, "7zG.exe");
                    if (File.Exists(sevenZipGui))
                    {
                        sevenZip = sevenZipGui;
                    }
                    else
                    {
                        return new Result(false, "7-Zip binaries not found. Select a valid 7-Zip folder in Settings, or install 7-Zip and ensure 7z.exe is on PATH.");
                    }
                }
            }

            // If an explicit path to 7z.exe was provided (i.e. the path contains a directory),
            // validate the dependent DLL (7z.dll) exists next to it. If we're falling back
            // to a PATH-resolved `7z.exe` (no directory component), skip this check because
            // the system-installed 7z may manage its DLLs differently.
            var sevenZipDir = Path.GetDirectoryName(sevenZip);
            if (!string.IsNullOrEmpty(sevenZipDir))
            {
                string sevenZipDll = Path.Combine(sevenZipDir, "7z.dll");
                if (!File.Exists(sevenZipDll))
                {
                    return new Result(false, "7-Zip DLL (7z.dll) not found next to 7z.exe. Select a valid 7-Zip folder in Settings.");
                }
            }

            // 7z.exe gives better console output than 7zG.exe
            string passwordArg = string.IsNullOrEmpty(password) ? "" : $" -p\"{password}\"";
            var arguments = $"x \"{archivePath}\" -o\"{outputDir}\" -y -bsp1 -bso1{passwordArg}";

            var psi = new ProcessStartInfo
            {
                FileName = sevenZip,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory
            };

            using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };

            bool detectedPasswordError = false;

            proc.OutputDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                log?.Report(e.Data);
                if (IsPasswordError(e.Data))
                {
                    detectedPasswordError = true;
                }
                var m = PercentRegex.Match(e.Data);
                if (m.Success && int.TryParse(m.Groups[1].Value, out var p))
                {
                    progress?.Report(Math.Clamp(p, 0, 100));
                }
            };
            proc.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                log?.Report("ERR: " + e.Data);
                if (IsPasswordError(e.Data))
                {
                    detectedPasswordError = true;
                }
            };

            try
            {
                ct.ThrowIfCancellationRequested();
                if (!proc.Start())
                {
                    return new Result(false, "Failed to start 7-Zip process.");
                }
                // Close the redirected standard input immediately so that if 7-Zip
                // attempts to prompt for a password on stdin it will receive EOF
                // instead of blocking forever. This ensures the process fails fast
                // and we can detect a password prompt via its output.
                try { proc.StandardInput.Close(); } catch { }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                using (ct.Register(() => TryKill(proc)))
                {
                    // WaitForExit() (no params) waits for both the process to exit AND
                    // all async output/error stream reads to complete, avoiding a race
                    // where Exited fires before password-error lines are processed.
                    await Task.Run(() => proc.WaitForExit(), ct).ConfigureAwait(false);
                    var exitCode = proc.ExitCode;
                    if (exitCode == 0)
                    {
                        progress?.Report(100);
                        return new Result(true, null);
                    }
                    return new Result(false, $"7-Zip exited with code {exitCode}.", detectedPasswordError);
                }
            }
            catch (OperationCanceledException)
            {
                TryKill(proc);
                throw;
            }
            catch (Exception ex)
            {
                return new Result(false, ex.Message);
            }
        }

        private static bool IsPasswordError(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            line = line.Trim();
            return line.Contains("Wrong password", StringComparison.OrdinalIgnoreCase)
                || line.Contains("Can not open encrypted archive", StringComparison.OrdinalIgnoreCase)
                || line.IndexOf("enter password", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("password required", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("encrypted archive", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("incorrect password", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void TryKill(Process p)
        {
            try
            {
                if (!p.HasExited)
                {
                    p.Kill(true);
                }
            }
            catch { }
        }
    }
}
