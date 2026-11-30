using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using NetworkConditionSimulator.Services;

namespace NetworkConditionSimulator
{
    internal static class Program
    {
        private static DiagnosticService? _diagnostics;
        private static string? _crashLogPath;

        [STAThread]
        static void Main()
        {
            // Initialize diagnostics first
            InitializeDiagnostics();

            try
            {
                _diagnostics?.Critical("Application", "Network Condition Simulator starting", new
                {
                    Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
                    OSVersion = Environment.OSVersion.ToString(),
                    Is64Bit = Environment.Is64BitOperatingSystem,
                    Framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                    CommandLine = Environment.CommandLine,
                    WorkingDirectory = Environment.CurrentDirectory
                });

                // Setup global exception handling
                SetupGlobalExceptionHandling();

                // Validate startup dependencies
                if (!ValidateStartupDependencies())
                {
                    return; // Error already shown
                }

                // Initialize Windows Forms
                ApplicationConfiguration.Initialize();

                // Check for admin - only required for system-wide backends
                // Local simulation (default) does NOT require admin
                bool isAdmin = IsRunningAsAdministrator();
                if (!isAdmin)
                {
                    _diagnostics?.Warning("Application", "Running without administrator privileges - local simulation only");
                }

                // Create and run main form
                var mainForm = new MainForm(isAdmin, _diagnostics!);
                Application.Run(mainForm);

                _diagnostics?.Critical("Application", "Application exited normally");
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                ShowCrashDialog(ex);
            }
            finally
            {
                _diagnostics?.Dispose();
            }
        }

        private static void InitializeDiagnostics()
        {
            try
            {
                var logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NetworkConditionSimulator", "Logs");

                _diagnostics = new DiagnosticService(logDir, "NetworkSimulator", 10, 10);
                _crashLogPath = Path.Combine(logDir, $"crash_{DateTime.UtcNow:yyyyMMdd_HHmmss}.log");
            }
            catch (Exception ex)
            {
                // Fallback - can't log diagnostics failure
                Debug.WriteLine($"Failed to initialize diagnostics: {ex.Message}");
            }
        }

        private static void SetupGlobalExceptionHandling()
        {
            // Handle UI thread exceptions
            Application.ThreadException += (sender, e) =>
            {
                _diagnostics?.Error("Application", "Unhandled UI thread exception", exception: e.Exception);
                LogCrash(e.Exception);
                ShowCrashDialog(e.Exception);
            };

            // Handle non-UI thread exceptions
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                {
                    _diagnostics?.Error("Application", "Unhandled non-UI thread exception", exception: ex);
                    LogCrash(ex);
                }
            };

            // Handle task scheduler exceptions
            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                _diagnostics?.Error("Application", "Unobserved task exception", exception: e.Exception);
                LogCrash(e.Exception);
                e.SetObserved();
            };
        }

        private static bool ValidateStartupDependencies()
        {
            try
            {
                // Check OS version
                if (!IsSupportedOS(out string osError))
                {
                    ShowError("Unsupported Operating System", osError);
                    return false;
                }

                // Check .NET runtime
                if (!IsNet8Available())
                {
                    ShowError(".NET 8 Required", "This application requires .NET 8 Runtime. Please install it from https://dotnet.microsoft.com/download/dotnet/8.0");
                    return false;
                }

                _diagnostics?.Info("Application", "Startup dependency validation passed");
                return true;
            }
            catch (Exception ex)
            {
                _diagnostics?.Error("Application", "Startup validation failed", exception: ex);
                ShowError("Startup Validation Failed", ex.Message);
                return false;
            }
        }

        private static bool IsSupportedOS(out string error)
        {
            error = "";
            var version = Environment.OSVersion.Version;

            // Require Windows 10 (10.0.10240) or later
            if (version.Major < 10 || (version.Major == 10 && version.Build < 10240))
            {
                error = $"Windows 10 (build 10240) or later required. Current: {version}";
                return false;
            }

            // Must be 64-bit
            if (!Environment.Is64BitOperatingSystem)
            {
                error = "32-bit operating systems are not supported";
                return false;
            }

            return true;
        }

        private static bool IsNet8Available()
        {
            // Check if we're running on .NET 8+
            var framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
            return framework.Contains("8.") || framework.Contains("9.") || framework.StartsWith(".NET Core");
        }

        private static bool IsRunningAsAdministrator()
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static void ShowError(string title, string message)
        {
            try
            {
                MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
                // Last resort
                Console.Error.WriteLine($"{title}: {message}");
            }
        }

        private static void ShowCrashDialog(Exception ex)
        {
            try
            {
                var message = $"The application encountered a fatal error and must close.\n\n" +
                    $"Error: {ex.Message}\n\n" +
                    $"Details have been logged to:\n{_crashLogPath}\n\n" +
                    $"Would you like to copy the error details to clipboard?";

                var result = MessageBox.Show(message, "Application Crash", MessageBoxButtons.YesNo, MessageBoxIcon.Error);

                if (result == DialogResult.Yes)
                {
                    try
                    {
                        Clipboard.SetText($"{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}");
                    }
                    catch (Exception clipEx)
                    {
                        _diagnostics?.Warning("Application", "Failed to copy crash details to clipboard", exception: clipEx);
                    }
                }
            }
            catch
            {
                // Ignore dialog errors
            }
        }

        private static void LogCrash(Exception ex)
        {
            try
            {
                if (!string.IsNullOrEmpty(_crashLogPath))
                {
                    var log = $@"CRASH REPORT
Time: {DateTime.UtcNow:u}
Version: {Assembly.GetExecutingAssembly().GetName().Version}
OS: {Environment.OSVersion}
Framework: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}
Process: {Process.GetCurrentProcess().Id}
Thread: {Thread.CurrentThread.ManagedThreadId}

Exception: {ex.GetType().FullName}
Message: {ex.Message}
StackTrace:
{ex.StackTrace}

--- Inner Exceptions ---
{GetInnerExceptions(ex)}
";
                    File.WriteAllText(_crashLogPath, log);
                }
            }
            catch
            {
                // Ignore crash logging failures
            }
        }

        private static string GetInnerExceptions(Exception ex)
        {
            var sb = new System.Text.StringBuilder();
            var current = ex.InnerException;
            int depth = 0;
            while (current != null && depth < 5)
            {
                sb.AppendLine($"  [Inner {depth + 1}] {current.GetType().Name}: {current.Message}");
                sb.AppendLine(current.StackTrace);
                current = current.InnerException;
                depth++;
            }
            return sb.ToString();
        }
    }
}