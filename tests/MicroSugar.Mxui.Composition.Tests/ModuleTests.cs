using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;

namespace MicroSugar.Mxui.Composition.Tests;

public static class ModuleLog
{
    public static readonly List<string> Entries = new();
}

public sealed class CoreModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        ModuleLog.Entries.Add("Core.Register");
        containerRegistry.RegisterSingleton<IClock, FixedClock>();
    }

    public void OnInitialized(IContainerProvider containerProvider)
    {
        // Types registered by modules are resolvable once the container is built.
        _ = containerProvider.Resolve<IClock>();
        ModuleLog.Entries.Add("Core.Init");
    }
}

public sealed class FeatureModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry) => ModuleLog.Entries.Add("Feature.Register");
    public void OnInitialized(IContainerProvider containerProvider) => ModuleLog.Entries.Add("Feature.Init");
}

public sealed class LazyModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry)
    {
        ModuleLog.Entries.Add("Lazy.Register");
        containerRegistry.Register<IGreeter, Greeter>();
    }

    public void OnInitialized(IContainerProvider containerProvider) => ModuleLog.Entries.Add("Lazy.Init");
}

public sealed class FailingModule : IModule
{
    public void RegisterTypes(IContainerRegistry containerRegistry) { }
    public void OnInitialized(IContainerProvider containerProvider) => throw new InvalidOperationException("boom");
}

[TestClass]
public sealed class ModuleTests : CompositionTestBase
{
    [TestInitialize]
    public void ClearLog() => ModuleLog.Entries.Clear();

    [TestMethod]
    public void ModulesRegisterBeforeBuildAndInitializeInDependencyOrder()
    {
        // Feature is added first but depends on Core.
        var bootstrapper = TestBootstrapper.Start(modules: c => c
            .AddModule<FeatureModule>("Feature", "Core")
            .AddModule<CoreModule>("Core"));

        CollectionAssert.AreEqual(new[] { "Core.Register", "Feature.Register", "Core.Init", "Feature.Init" }, ModuleLog.Entries);
        CollectionAssert.AreEqual(new[] { "RegisterTypes", "ConfigureModuleCatalog", "ConfigureRegionAdapterMappings", "CreateShell", "InitializeModules", "OnInitialized" }, bootstrapper.Steps);
        Assert.IsTrue(bootstrapper.Container.Resolve<IModuleManager>().Modules.All(m => m.State == ModuleState.Initialized));
    }

    [TestMethod]
    public void OnDemandModuleRegistersEarlyButInitializesOnLoad()
    {
        var bootstrapper = TestBootstrapper.Start(modules: c => c
            .AddModule<CoreModule>("Core")
            .AddModule<LazyModule>("Lazy", InitializationMode.OnDemand, "Core"));

        CollectionAssert.AreEqual(new[] { "Core.Register", "Lazy.Register", "Core.Init" }, ModuleLog.Entries);
        // Its registrations already work.
        Assert.IsInstanceOfType<Greeter>(bootstrapper.Container.Resolve<IGreeter>());

        var manager = bootstrapper.Container.Resolve<IModuleManager>();
        var loaded = new List<string>();
        manager.LoadModuleCompleted += (_, e) => loaded.Add(e.ModuleInfo.ModuleName);
        manager.LoadModule("Lazy");
        manager.LoadModule("Lazy"); // second call is a no-op

        CollectionAssert.AreEqual(new[] { "Core.Register", "Lazy.Register", "Core.Init", "Lazy.Init" }, ModuleLog.Entries);
        CollectionAssert.AreEqual(new[] { "Lazy" }, loaded);
    }

    [TestMethod]
    public void DefaultModuleNameIsTheTypeName()
    {
        var catalog = new ModuleCatalog();
        catalog.AddModule<CoreModule>();
        Assert.AreEqual(nameof(CoreModule), catalog.Modules.Single().ModuleName);
        Assert.ThrowsExactly<ModularityException>(() => catalog.AddModule<CoreModule>());
    }

    [TestMethod]
    public void CyclicDependenciesAreRejected()
    {
        var catalog = new ModuleCatalog();
        catalog.AddModule<CoreModule>("A", "B").AddModule<FeatureModule>("B", "A");
        Assert.ThrowsExactly<CyclicDependencyFoundException>(catalog.Initialize);
    }

    [TestMethod]
    public void MissingDependencyIsRejected()
    {
        var catalog = new ModuleCatalog();
        catalog.AddModule<CoreModule>("A", "Missing");
        Assert.ThrowsExactly<ModularityException>(catalog.Initialize);
    }

    [TestMethod]
    public void WhenAvailableModuleCannotDependOnOnDemandModule()
    {
        var catalog = new ModuleCatalog();
        catalog.AddModule<LazyModule>("Lazy", InitializationMode.OnDemand).AddModule<CoreModule>("Core", "Lazy");
        Assert.ThrowsExactly<ModularityException>(catalog.Initialize);
    }

    [TestMethod]
    public void InitializationFailureIsReportedAsModuleInitializeException()
    {
        var error = Assert.ThrowsExactly<ModuleInitializeException>(() => TestBootstrapper.Start(modules: c => c.AddModule<FailingModule>()));
        Assert.AreEqual(nameof(FailingModule), error.ModuleName);
        Assert.AreEqual("boom", error.InnerException!.Message);
    }
}
