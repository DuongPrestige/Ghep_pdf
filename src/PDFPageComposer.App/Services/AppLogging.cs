using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Serilog;

namespace PDFPageComposer.App.Services;

/// <summary>
/// Local Serilog configuration. The log lives under %LOCALAPPDATA% (always writable, independent of the install
/// folder and of the working directory the app was started from) and is shared by every running instance.
/// </summary>
public static class AppLogging
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [pid {ProcessId}] {Message:lj}{NewLine}{Exception}";

    public static string LogDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PDFPageComposer",
        "logs");

    public static void Configure()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.WithProperty("ProcessId", Environment.ProcessId)
            .WriteTo.File(
                Path.Combine(LogDirectory, "pdf-page-composer-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                shared: true,
                outputTemplate: OutputTemplate)
            .CreateLogger();
    }

    /// <summary>Environment facts that explain most "works here, fails there" reports. No user data.</summary>
    public static void LogEnvironment()
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        Log.Information(
            "PDF Page Composer {Version} started. Exe folder: {ExeFolder}; working folder: {WorkingFolder}",
            version,
            AppContext.BaseDirectory,
            Environment.CurrentDirectory);
        Log.Information(
            "OS {OS} ({Architecture}), .NET {Runtime}, culture {Culture}/{UiCulture}, ANSI code page {CodePage}",
            RuntimeInformation.OSDescription,
            RuntimeInformation.OSArchitecture,
            RuntimeInformation.FrameworkDescription,
            CultureInfo.CurrentCulture.Name,
            CultureInfo.CurrentUICulture.Name,
            GetAnsiCodePage());
    }

    private static uint GetAnsiCodePage() => GetACP();

    [DllImport("kernel32.dll")]
    private static extern uint GetACP();
}
