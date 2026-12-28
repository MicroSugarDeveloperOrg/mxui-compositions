using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace MicroSugar.Mxui.Composition;

/// <summary>
/// UI-agnostic start-up sequence of Prism 8's <c>PrismApplicationBase</c>. UI adapters wrap it
/// (for mxui: <c>CompositionApplication</c>) and add their own registrations.
/// <list type="number">
/// <item>create the container and publish it through <see cref="ContainerLocator"/>;</item>
/// <item><see cref="RegisterRequiredTypes"/> → <see cref="RegisterTypes"/>;</item>
/// <item><see cref="ConfigureModuleCatalog"/>, then every module's <c>RegisterTypes</c>;</item>
/// <item>build the container;</item>
/// <item><see cref="ConfigureRegionAdapterMappings"/>;</item>
/// <item><see cref="CreateShell"/> → <see cref="RegionManager.UpdateRegions"/> → <see cref="InitializeShell"/>;</item>
/// <item><see cref="InitializeModules"/> (<c>OnInitialized</c> of the when-available modules);</item>
/// <item><see cref="OnInitialized"/>.</item>
/// </list>
/// Step 3 differs from Prism with Unity: module types are registered before the container is built,
/// because Microsoft DI cannot add registrations later.
/// </summary>
public abstract class CompositionBootstrapper
{
    private IContainerExtension? _containerExtension;

    public IContainerProvider Container => _containerExtension ?? throw new InvalidOperationException("Run has not been called.");

    /// <summary>The shell returned by <see cref="CreateShell"/>.</summary>
    public object? Shell { get; private set; }

    public void Run()
    {
        ContainerLocator.ResetContainer();
        ContainerLocator.SetContainerExtension(CreateContainerExtension);
        var container = _containerExtension = ContainerLocator.Current;

        RegisterRequiredTypes(container);
        RegisterTypes(container);

        var catalog = CreateModuleCatalog();
        container.RegisterInstance<IModuleCatalog>(catalog);
        ConfigureModuleCatalog(catalog);
        ModuleManager.RegisterModuleTypes(catalog, container);

        container.FinalizeExtension();

        ConfigureRegionAdapterMappings(container.Resolve<RegionAdapterMappings>());

        var shell = Shell = CreateShell();
        RegionManager.UpdateRegions();
        if (shell is not null) InitializeShell(shell);

        InitializeModules();
        OnInitialized();
    }

    protected virtual IContainerExtension CreateContainerExtension() => new ServiceCollectionContainerExtension();

    /// <summary>
    /// Core services. Adapters call the base and then register their <see cref="IViewModelBinder"/>,
    /// dialog windows and region adapters. The event aggregator and dialog service use <see cref="CreateUiSynchronizationContext"/>.
    /// </summary>
    protected virtual void RegisterRequiredTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterSingleton<IEventAggregator>(() => new EventAggregator(CreateUiSynchronizationContext()));
        containerRegistry.RegisterSingleton<IViewModelBinder, DefaultViewModelBinder>();
        containerRegistry.RegisterSingleton<IDialogService>(c =>
            new DialogService(c, c.Resolve<ViewRegistry>(), c.Resolve<IViewModelBinder>(), CreateUiSynchronizationContext()));
        containerRegistry.RegisterSingleton<IRegionViewRegistry, RegionViewRegistry>();
        containerRegistry.RegisterSingleton<IRegionManager, RegionManager>();
        containerRegistry.RegisterSingleton<RegionAdapterMappings>();
        containerRegistry.Register<IRegionNavigationService, RegionNavigationService>();
        containerRegistry.RegisterSingleton<IModuleManager, ModuleManager>();
    }

    /// <summary>The UI thread's context, for <see cref="ThreadOption.UIThread"/> subscriptions and asynchronous dialog confirmation.</summary>
    protected virtual SynchronizationContext? CreateUiSynchronizationContext() => SynchronizationContext.Current;

    protected abstract void RegisterTypes(IContainerRegistry containerRegistry);

    protected virtual IModuleCatalog CreateModuleCatalog() => new ModuleCatalog();

    protected virtual void ConfigureModuleCatalog(IModuleCatalog moduleCatalog) { }

    protected virtual void ConfigureRegionAdapterMappings(RegionAdapterMappings regionAdapterMappings) { }

    protected abstract object? CreateShell();

    protected virtual void InitializeShell(object shell) { }

    protected virtual void InitializeModules() => Container.Resolve<IModuleManager>().Run();

    protected virtual void OnInitialized() { }
}
