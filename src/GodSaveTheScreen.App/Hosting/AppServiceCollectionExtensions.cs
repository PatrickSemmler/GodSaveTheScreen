using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Editor;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.App.ViewModels;
using GodSaveTheScreen.App.Views;
using GodSaveTheScreen.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GodSaveTheScreen.App.Hosting;

public static class AppServiceCollectionExtensions
{
    public static IServiceCollection AddAppServices(this IServiceCollection services)
    {
        services.AddSingleton<IWindowFactory, WindowFactory>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IImageInsertDialogs, ImageInsertDialogs>();
        services.AddSingleton<GodSaveTheScreen.Core.Ocr.IOcrService, GodSaveTheScreen.Ocr.WindowsOcrService>();
        services.AddSingleton<IOcrResultPresenter, OcrResultPresenter>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<GlobalExceptionHandler>();
        services.AddSingleton<IWindowExclusionService, WindowExclusionService>();
        services.AddSingleton<IWindowVisibilityService, WindowVisibilityService>();
        services.AddSingleton<IModalDialogProbe, ModalDialogProbe>();
        services.AddSingleton<ICountdownService, CountdownService>();
        services.AddSingleton<ISelectionService, SelectionService>();
        services.AddSingleton<IScrollCaptureKeys, ScrollCaptureKeys>();
        services.AddSingleton<IScrollCaptureViewFactory, ScrollCaptureViewFactory>();
        services.AddSingleton<IScrollCaptureSession, ScrollCaptureSession>();
        services.AddSingleton<ILastRegionStore, LastRegionStore>();
        services.AddSingleton<IAutostartRegistry, RunKeyAutostartRegistry>();
        services.AddSingleton<IAutostartService, AutostartService>();
        services.AddSingleton<IHelpService, HelpService>();
        services.AddSingleton<IAppShell, AppShell>();
        services.AddSingleton<ISessionState, SessionState>();

        // Update-Hinweis: erster Netzwerkzugriff der Anwendung, nur mit Zustimmung und ohne Sperre.
        services.AddSingleton<IPolicyValueReader, RegistryPolicyValueReader>();
        services.AddSingleton<GodSaveTheScreen.Core.Updates.IUpdateCheckLock, UpdateCheckLock>();
        services.AddSingleton<IGitHubReleaseClient>(_ => new GitHubReleaseClient(AppInfo.RepositoryUrl, AppInfo.Version.ToString()));
        services.AddSingleton<UpdateCheckService>();
        services.AddSingleton<IUpdateCheckService>(sp => sp.GetRequiredService<UpdateCheckService>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<UpdateCheckService>());
        services.AddSingleton<FirstRunHint>();

        // Ziele eines aufgenommenen Bildes (Hinweis, Menü); die Reihenfolge ist die der Anzeige.
        services.AddSingleton<ICaptureDestination, EditDestination>();
        services.AddSingleton<ICaptureDestination, CopyDestination>();
        services.AddSingleton<SaveDestination>();
        services.AddSingleton<ICaptureDestination>(sp => sp.GetRequiredService<SaveDestination>());
        services.AddSingleton<ICaptureSessionSaver>(sp => sp.GetRequiredService<SaveDestination>());
        services.AddSingleton<ICaptureDestination, SaveAsDestination>();
        services.AddSingleton<ICaptureResultViewFactory, CaptureResultViewFactory>();
        services.AddSingleton<ICaptureResultPresenter, CaptureToastHost>();

        // Reihenfolge der Nachaufnahme-Aktionen ist fest: Zwischenablage, Auto-Speichern, Editor/Hinweis/Menü.
        services.AddSingleton<IPostCaptureAction, CopyToClipboardAction>();
        services.AddSingleton<IPostCaptureAction, AutoSaveAction>();
        services.AddSingleton<IPostCaptureAction, PresentCaptureAction>();
        services.AddSingleton<CaptureCoordinator>();
        services.AddSingleton<ICaptureLauncher>(sp => sp.GetRequiredService<CaptureCoordinator>());
        services.AddSingleton<IEditorService, EditorService>();
        services.AddSingleton<AutoBackupService>();
        services.AddSingleton<IAutoBackupService>(sp => sp.GetRequiredService<AutoBackupService>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<AutoBackupService>());
        services.AddSingleton<IHostedService, JumpListService>();
        services.AddSingleton<IToolDefaultsService, ToolDefaultsService>();

        services.AddSingleton<TrayService>();
        services.AddSingleton<INotificationService>(sp => sp.GetRequiredService<TrayService>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<TrayService>());
        services.AddSingleton<HotkeyService>();
        services.AddSingleton<IHotkeyService>(sp => sp.GetRequiredService<HotkeyService>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<HotkeyService>());

        services.AddSingleton<CommandLineHandler>();

        services.AddTransient<StartViewModel>();
        services.AddTransient<StartWindow>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<SettingsWindow>();
        return services;
    }
}
