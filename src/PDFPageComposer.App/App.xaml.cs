using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PDFPageComposer.App.Services;
using PDFPageComposer.App.ViewModels;
using Serilog;

namespace PDFPageComposer.App;

public partial class App : Application
{
    private ServiceProvider? serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppLogging.Configure();
        RegisterGlobalExceptionHandlers();
        Log.Information("Application startup begin");
        AppLogging.LogEnvironment();

        var services = new ServiceCollection();
        services.AddPdfPageComposer();
        Log.Information("Services configured");
        serviceProvider = services.BuildServiceProvider();
        Log.Information("Service provider built");

        var viewModel = serviceProvider.GetRequiredService<MainViewModel>();
        Log.Information("MainViewModel resolved");
        viewModel.CheckRecoveryOnStartupAsync(CancellationToken.None).GetAwaiter().GetResult();
        Log.Information("Recovery check completed");

        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                Log.Information("MainWindow show begin");
                var mainWindow = serviceProvider.GetRequiredService<MainWindow>();
                Log.Information("MainWindow resolved");
                MainWindow = mainWindow;
                mainWindow.Show();
                mainWindow.Activate();
                Log.Information("MainWindow show called");

                // Opened with a saved session (double-click / "Open with" a .ppc file).
                var projectPath = e.Args.FirstOrDefault(arg =>
                    string.Equals(System.IO.Path.GetExtension(arg), MainViewModel.ProjectFileExtension, StringComparison.OrdinalIgnoreCase));
                if (projectPath is not null)
                {
                    Dispatcher.BeginInvoke(async () => await viewModel.OpenProjectAsync(projectPath, CancellationToken.None));
                }
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Failed to show MainWindow");
                MessageBox.Show(ex.Message, "PDF Page Composer startup error", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        });
    }

    /// <summary>
    /// Last line of defence: an exception nobody caught (for example one thrown by an async command) is written to
    /// the log and shown to the user instead of closing the application without a word.
    /// </summary>
    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled exception on the UI thread");
        e.Handled = true;
        MessageBox.Show(
            $"Đã xảy ra lỗi không mong muốn:\n{e.Exception.Message}\n\n" +
            $"Chi tiết đã được ghi vào log:\n{AppLogging.LogDirectory}\n\n" +
            "Bạn có thể tiếp tục dùng ứng dụng. Nếu lỗi lặp lại, hãy gửi file log cho người hỗ trợ.",
            "PDF Page Composer - Lỗi",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception, terminating: {IsTerminating}", e.IsTerminating);
        Log.CloseAndFlush();
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unobserved task exception");
        e.SetObserved();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("Application exit with code {ExitCode}", e.ApplicationExitCode);
        serviceProvider?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
