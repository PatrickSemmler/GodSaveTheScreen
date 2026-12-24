using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Messaging;
using GodSaveTheScreen.App.Hosting;
using GodSaveTheScreen.App.Localization;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace GodSaveTheScreen.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Lebenszyklus über OnExit")]
public partial class App : Application
{
    private IHost? _host;
    private SingleInstanceService? _singleInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.TryAcquire(e.Args))
        {
            Shutdown();
            return;
        }

        var paths = AppPaths.ForCurrentProcess();
        var levelSwitch = new LoggingLevelSwitch(LogEventLevel.Information);
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(levelSwitch)
            .WriteTo.File(
                Path.Combine(paths.LogDirectory, "log-.txt"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7)
            .CreateLogger();

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(Log.Logger, dispose: true);
        builder.Services
            .AddCore(paths)
            .AddCapture()
            .AddRendering()
            .AddAppServices();

        _host = builder.Build();
        var services = _host.Services;

        var settings = services.GetRequiredService<ISettingsService>().Current;
        levelSwitch.MinimumLevel = ToSerilog(settings.LogLevel);
        CultureInitializer.Apply(settings.Language);

        var logger = services.GetRequiredService<ILogger<App>>();
        logger.LogInformation(
            "GodSaveTheScreen {Version} gestartet (portabel: {Portable}, Daten: {Data})",
            typeof(App).Assembly.GetName().Version, paths.IsPortable, paths.DataDirectory);

        _ = Task.Run(() => DragTempFiles.Cleanup(DragTempFiles.Directory, DragTempFiles.MaxAge, DateTime.Now, logger));

        services.GetRequiredService<GlobalExceptionHandler>().Register(this);
        services.GetRequiredService<IThemeService>().Apply();

        var commandLine = services.GetRequiredService<CommandLineHandler>();
        WeakReferenceMessenger.Default.Register(commandLine);
        _singleInstance.StartServer(logger);

        services.GetRequiredService<IAutostartService>().RepairPath();
        await _host.StartAsync();

        var options = CommandLineParser.Parse(e.Args);
        var showStartWindow = !options.Tray && !settings.StartInTray && options.Capture is null;
        if (showStartWindow)
        {
            services.GetRequiredService<IAppShell>().ShowStartWindow();
        }

        if (e.Args.Length > 0)
        {
            commandLine.Handle(e.Args);
        }

        services.GetRequiredService<FirstRunHint>().ShowIfNeeded();

        // Nach einem Absturz verbliebene Sicherungen anbieten (nach dem Start der Fenster, damit der Dialog sichtbar ist).
        await services.GetRequiredService<IAutoBackupService>().RecoverAsync();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (e.Cancel)
        {
            return;
        }

        // Danach schließt WPF alle Fenster, ohne ein Cancel zu beachten: ungespeicherte Arbeit vorher sichern.
        try
        {
            _host?.Services.GetService<IAutoBackupService>()?.SecureForSessionEnd();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Sicherung beim Sitzungsende fehlgeschlagen");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            // Ungesicherte Bilder aus Hinweisen und Menü werden gespeichert, nicht verworfen (ohne Rückfrage).
            try
            {
                _host.Services.GetService<GodSaveTheScreen.App.Capture.ICaptureResultPresenter>()?.SecureAllAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Ungesicherte Aufnahmen konnten beim Beenden nicht gespeichert werden");
            }

            _host.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        _singleInstance?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private static LogEventLevel ToSerilog(LogLevelSetting level) => level switch
    {
        LogLevelSetting.Verbose => LogEventLevel.Verbose,
        LogLevelSetting.Debug => LogEventLevel.Debug,
        LogLevelSetting.Warning => LogEventLevel.Warning,
        LogLevelSetting.Error => LogEventLevel.Error,
        _ => LogEventLevel.Information,
    };
}
