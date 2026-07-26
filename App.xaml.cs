using System;
using System.Windows;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.VisualBasic.FileIO;
using System.Diagnostics;
using ExtractNow.Services;
using ExtractNow.Views;

namespace ExtractNow
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var settings = new SettingsService();

            // Removed proactive association metadata registration to avoid app appearing in Open With after cleanup.

            // Normalize and validate incoming archive argument robustly.
            string? archivePath = null;
            if (e.Args.Length > 0 && !string.IsNullOrWhiteSpace(e.Args[0]))
            {
                try
                {
                    var raw = e.Args[0].Trim();
                    // Remove surrounding quotes if present and expand any environment variables
                    raw = raw.Trim('"');
                    raw = Environment.ExpandEnvironmentVariables(raw);
                    // Attempt to get a full path; if that fails, fall back to raw value
                    try { raw = Path.GetFullPath(raw); } catch { }
                    if (File.Exists(raw)) archivePath = raw;
                }
                catch { }
            }

            bool hasFileArg = archivePath != null;

            // Always use the native shell progress dialog for association launches when a file was provided.
            bool useNativeProgressOnAssoc = hasFileArg;

            // If a size threshold is set and the archive exceeds it, force-show the window
            if (hasFileArg && settings.ShowWindowThresholdMB > 0)
            {
                try
                {
                    var fi = new FileInfo(e.Args[0]);
                    long thresholdBytes = (long)settings.ShowWindowThresholdMB * 1024L * 1024L;
                    if (fi.Exists && fi.Length >= thresholdBytes)
                    {
                        useNativeProgressOnAssoc = false;
                    }
                }
                catch { }
            }

            // If launching with a file, perform extraction here without creating the main window.
            // This avoids any side-effects of constructing or showing the main UI and makes the
            // native progress dialog the only visible UI for association launches.
            if (useNativeProgressOnAssoc && hasFileArg)
            {
                // archivePath was normalized above
                // Log startup for diagnostics (appends; avoid throwing on IO errors)
                try
                {
                    var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExtractNow_startup.log");
                    System.IO.File.AppendAllText(logPath, DateTime.Now.ToString("o") + " - Association launch for: " + archivePath + Environment.NewLine);
                }
                catch { }
                Views.ProgressWindow? progressWnd = null;
                try
                {
                    progressWnd = new Views.ProgressWindow();
                    progressWnd.Show();
                }
                catch (Exception ex)
                {
                    // If native progress dialog cannot be created, log and fall back to main window extraction
                    try
                    {
                        var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExtractNow_startup.log");
                        System.IO.File.AppendAllText(logPath, DateTime.Now.ToString("o") + " - Failed to show native progress dialog: " + ex.Message + Environment.NewLine);
                    }
                    catch { }
                    progressWnd = null;
                }

                var cts = new CancellationTokenSource();
                progressWnd.Cancellation = cts;

                var extractor = new Services.Extractor(settings);

                System.IProgress<int> progress = new System.Progress<int>(p =>
                {
                    try { progressWnd.SetProgress(p); } catch { }
                });

                var log = new Progress<string>(line => { /* Intentionally silent here; main window is not created */ });

                // If we couldn't create the native progress dialog, fall back to creating the main UI
                if (progressWnd == null)
                {
                    try
                    {
                        var fallbackMain = new MainWindow();
                        MainWindow = fallbackMain;
                        fallbackMain.Show();
                        _ = fallbackMain.StartExtraction(archivePath);
                        return;
                    }
                    catch { /* best-effort fallback; continue to background extraction without UI */ }
                }

                // Run extraction on a background task but perform any UI prompts on the
                // application's dispatcher when required (password prompt, etc.).
                _ = Task.Run(async () =>
                {
                    string outDirBase = Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory;
                    string outDir = Path.Combine(outDirBase, Path.GetFileNameWithoutExtension(archivePath));
                    try
                    {
                        if (Directory.Exists(outDir))
                        {
                            string timestamp = DateTime.Now.ToString("yyMMdd\\THHmmss");
                            string folderName = Path.GetFileNameWithoutExtension(archivePath);
                            outDir = Path.Combine(outDirBase, $"{folderName}_ExtractNow_{timestamp}");
                        }
                        Directory.CreateDirectory(outDir);
                        Dispatcher.Invoke(() => progressWnd.SetDestination(outDir));

                        var result = await extractor.ExtractAsync(archivePath, outDir, progress, log, cts.Token).ConfigureAwait(false);

                        if (result.Success)
                        {
                            try { progress.Report(100); } catch { }
                            // Attempt delete if enabled
                            if (settings.DeleteArchiveAfterExtraction)
                            {
                                const int maxAttempts = 5;
                                int attempt = 0;
                                bool deleted = false;
                                while (attempt < maxAttempts && !deleted)
                                {
                                    attempt++;
                                    try
                                    {
                                        await Task.Delay(250 * attempt).ConfigureAwait(false);
                                        if (File.Exists(archivePath))
                                        {
                                            FileSystem.DeleteFile(
                                                archivePath,
                                                UIOption.OnlyErrorDialogs,
                                                RecycleOption.SendToRecycleBin);
                                        }
                                        deleted = true;
                                    }
                                    catch
                                    {
                                        if (attempt >= maxAttempts) break;
                                    }
                                }
                            }

                            // Open output folder if configured
                            if (settings.OpenOutputFolderOnComplete && Directory.Exists(outDir))
                            {
                                try
                                {
                                    Process.Start(new ProcessStartInfo
                                    {
                                        FileName = outDir,
                                        UseShellExecute = true,
                                        Verb = "open"
                                    });
                                }
                                catch { }
                            }

                            // Close app if configured
                            if (settings.CloseAppAfterExtraction)
                            {
                                try { await Task.Delay(200).ConfigureAwait(false); } catch { }
                                Dispatcher.Invoke(() => Shutdown());
                            }
                        }
                        else if (result.IsPasswordProtected)
                        {
                            // Password prompt loop must run on UI thread
                            await Dispatcher.InvokeAsync(async () =>
                            {
                                bool firstAttempt = true;
                                while (true)
                                {
                                    var passwordWnd = new Views.PasswordPromptWindow
                                    {
                                        WindowStartupLocation = WindowStartupLocation.CenterScreen
                                    };

                                    if (!firstAttempt)
                                    {
                                        passwordWnd.ShowError("Wrong password. Please try again.");
                                    }

                                    if (passwordWnd.ShowDialog() != true || !passwordWnd.PasswordEntered)
                                    {
                                        break;
                                    }

                                    string? password = passwordWnd.Password;
                                    firstAttempt = false;
                                    try { progress.Report(0); } catch { }
                                    var retryResult = await extractor.ExtractAsync(archivePath, outDir, progress, log, cts.Token, password).ConfigureAwait(false);
                                    if (retryResult.Success)
                                    {
                                        // handle same post-success actions
                                        if (settings.DeleteArchiveAfterExtraction)
                                        {
                                            try
                                            {
                                                FileSystem.DeleteFile(
                                                    archivePath,
                                                    UIOption.OnlyErrorDialogs,
                                                    RecycleOption.SendToRecycleBin);
                                            }
                                            catch { }
                                        }
                                        if (settings.OpenOutputFolderOnComplete && Directory.Exists(outDir))
                                        {
                                            try
                                            {
                                                Process.Start(new ProcessStartInfo { FileName = outDir, UseShellExecute = true, Verb = "open" });
                                            }
                                            catch { }
                                        }
                                        if (settings.CloseAppAfterExtraction)
                                        {
                                            Dispatcher.Invoke(() => Shutdown());
                                        }
                                        break;
                                    }
                                    else if (!retryResult.IsPasswordProtected)
                                    {
                                        break; // other error
                                    }
                                }
                            }).Task.ConfigureAwait(false);
                        }
                    }
                    catch
                    {
                        // Swallow; we don't want to crash the app from the startup path
                    }
                    finally
                    {
                        try { Dispatcher.Invoke(() => progressWnd.Close()); } catch { }
                    }
                });

                // Do not create/show the main window when using native progress on assoc
                return;
            }

            // Otherwise fall back to normal behavior (create main window and show as appropriate)
            var main = new MainWindow();
            MainWindow = main;

            // Show the main window when not launching with native progress
            main.Show();
            if (hasFileArg)
            {
                // Start extraction with no native progress window (main will manage UI)
                _ = main.StartExtraction(e.Args[0]);
            }
        }
    }
}
