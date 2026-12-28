using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Composition;

/// <summary>Data context of mxui drawing elements (<see cref="DrawingElement.DataContext"/>).</summary>
public sealed class MxuiViewModelBinder : IViewModelBinder
{
    private readonly DefaultViewModelBinder _fallback = new();

    public object? GetDataContext(object view) =>
        view is DrawingElement element ? element.DataContext : _fallback.GetDataContext(view);

    public void SetDataContext(object view, object? dataContext)
    {
        if (view is DrawingElement element) element.DataContext = dataContext;
        else _fallback.SetDataContext(view, dataContext);
    }
}

/// <summary>Kept for existing callers; mxui itself has <see cref="MicroSugar.Mxui.MxuiDispatcherExtensions"/> now.</summary>
public static class MxuiDispatcherExtensions
{
    /// <summary>Queues <paramref name="action"/> on the UI thread and returns at once.</summary>
    [Obsolete("Call dispatcher.Post(action), which is part of Mxui.Core.")]
    public static void Post(IMxuiDispatcher dispatcher, Action action) => MicroSugar.Mxui.MxuiDispatcherExtensions.Post(dispatcher, action);
}

/// <summary>Posts to the mxui UI thread; used for <c>ThreadOption.UIThread</c> event subscriptions.</summary>
public sealed class MxuiSynchronizationContext : SynchronizationContext
{
    private readonly IMxuiDispatcher _dispatcher;

    public MxuiSynchronizationContext(IMxuiDispatcher dispatcher) => _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    public override void Post(SendOrPostCallback d, object? state) => _dispatcher.Post(() => d(state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (_dispatcher.IsInvokeRequired) _dispatcher.Invoke(() => d(state));
        else d(state);
    }

    public override SynchronizationContext CreateCopy() => new MxuiSynchronizationContext(_dispatcher);
}

/// <summary>
/// <see cref="CompositionBootstrapper"/> with the mxui services: <see cref="MxuiViewModelBinder"/>,
/// both dialog hosts (<see cref="DialogWindowNames.Overlay"/> and <see cref="DialogWindowNames.Native"/>; the
/// default is <see cref="MxuiDialogOptions.DefaultWindowName"/>), the <see cref="DrawingContentControl"/>
/// region adapter and a UI-thread synchronization context for events.
/// </summary>
public abstract class MxuiCompositionBootstrapper : CompositionBootstrapper
{
    public MxuiDialogOptions DialogOptions { get; } = new();

    protected override void RegisterRequiredTypes(IContainerRegistry containerRegistry)
    {
        base.RegisterRequiredTypes(containerRegistry);
        ConfigureDialogs(DialogOptions);
        containerRegistry.RegisterSingleton<IViewModelBinder, MxuiViewModelBinder>();
        containerRegistry.RegisterInstance(DialogOptions);
        containerRegistry.RegisterSingleton<MxuiDialogHost>();
        containerRegistry.RegisterDialogWindow<OverlayDialogWindow>(DialogWindowNames.Overlay);
        containerRegistry.RegisterDialogWindow<NativeDialogWindow>(DialogWindowNames.Native);
        // Unnamed = the configured default; a later RegisterDialogWindow<T>() replaces it.
        var options = DialogOptions;
        containerRegistry.Register<IDialogWindow>(c => c.Resolve<IDialogWindow>(options.DefaultWindowName));
    }

    /// <summary>Adjust dialog presentation (default window, native modal runner…).</summary>
    protected virtual void ConfigureDialogs(MxuiDialogOptions options) { }

    protected override SynchronizationContext? CreateUiSynchronizationContext() =>
        MxuiDialogHost.Application is { } application ? new MxuiSynchronizationContext(application.Dispatcher) : base.CreateUiSynchronizationContext();

    protected override void ConfigureRegionAdapterMappings(RegionAdapterMappings regionAdapterMappings)
    {
        base.ConfigureRegionAdapterMappings(regionAdapterMappings);
        regionAdapterMappings.RegisterMapping<DrawingContentControl>(new ContentControlRegionAdapter());
    }
}

/// <summary>
/// Prism-style application base for mxui (Prism 8: <c>PrismApplication</c>). Override
/// <see cref="RegisterTypes"/> and <see cref="CreateShell"/>; the shell is the first window.
/// </summary>
public abstract class CompositionApplication : MxuiApplication
{
    private Bootstrapper? _bootstrapper;

    /// <summary>The application container (after start-up).</summary>
    public IContainerProvider Container => _bootstrapper?.Container ?? throw new InvalidOperationException("The application has not been created yet.");

    protected abstract void RegisterTypes(IContainerRegistry containerRegistry);

    /// <summary>Creates the main window; regions it declares are created before modules initialize.</summary>
    protected abstract IVirtualView CreateShell();

    protected virtual void ConfigureModuleCatalog(IModuleCatalog moduleCatalog) { }

    protected virtual void ConfigureRegionAdapterMappings(RegionAdapterMappings regionAdapterMappings) { }

    protected virtual void ConfigureDialogs(MxuiDialogOptions options) { }

    protected virtual void InitializeShell(IVirtualView shell) { }

    /// <summary>Runs after modules are initialized (initial navigation goes here).</summary>
    protected virtual void OnInitialized() { }

    protected virtual IContainerExtension CreateContainerExtension() => new ServiceCollectionContainerExtension();

    protected override Task<IVirtualView?> OnCreating()
    {
        _bootstrapper = new Bootstrapper(this);
        _bootstrapper.Run();
        return Task.FromResult((IVirtualView?)_bootstrapper.Shell);
    }

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    private sealed class Bootstrapper(CompositionApplication application) : MxuiCompositionBootstrapper
    {
        protected override IContainerExtension CreateContainerExtension() => application.CreateContainerExtension();
        protected override void ConfigureDialogs(MxuiDialogOptions options) => application.ConfigureDialogs(options);
        protected override void RegisterTypes(IContainerRegistry containerRegistry) => application.RegisterTypes(containerRegistry);
        protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog) => application.ConfigureModuleCatalog(moduleCatalog);

        protected override void ConfigureRegionAdapterMappings(RegionAdapterMappings regionAdapterMappings)
        {
            base.ConfigureRegionAdapterMappings(regionAdapterMappings);
            application.ConfigureRegionAdapterMappings(regionAdapterMappings);
        }

        protected override object? CreateShell() => application.CreateShell();
        protected override void InitializeShell(object shell) => application.InitializeShell((IVirtualView)shell);
        protected override void OnInitialized() => application.OnInitialized();
    }
}
