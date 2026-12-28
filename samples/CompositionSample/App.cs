using CompositionSample.Modules;
using CompositionSample.ViewModels;
using CompositionSample.Views;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Composition;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls.Styles;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif
namespace CompositionSample;

/// <summary>
/// Prism-shaped start-up on mxui: the same overrides a WPF <c>PrismApplication</c> has
/// (RegisterTypes, ConfigureModuleCatalog, CreateShell, OnInitialized).
/// </summary>
public sealed class App : CompositionApplication
{
    public App() => Styles.Add(global::CompositionSample.Resources.Styles.MainViewStyles.Create());

    protected override void OnConfigureApplication(ApplicationBuilder builder)
    {
        builder.UseAntDesignTheme();
#if MXUI_HOT_RELOAD
        builder.UseHotReload();
#endif
    }

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterSingleton<IGreetingService, GreetingService>();
        containerRegistry.RegisterForNavigation<HomeView, HomeViewModel>("Home");
        containerRegistry.RegisterForNavigation<SettingsView, SettingsViewModel>("Settings");
        containerRegistry.RegisterDialog<ConfirmDialogView, ConfirmDialogViewModel>("Confirm");
    }

    protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog) => moduleCatalog.AddModule<StatusModule>();

    protected override IVirtualView CreateShell() => new ShellWindow(this, Container);

    protected override void OnInitialized() => Container.Resolve<IRegionManager>().RequestNavigate(RegionNames.Main, "Home");

    protected override void OnRunning()
    {
        base.OnRunning();
        if (MainWindow is ShellWindow shell) SelfTest.StartIfRequested(this, Container, shell.ViewModel);
    }
}
