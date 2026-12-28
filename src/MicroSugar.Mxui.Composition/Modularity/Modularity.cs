using System.Collections.ObjectModel;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Modularity;

/// <summary>Prism 8: <c>Prism.Modularity.IModule</c>.</summary>
public interface IModule
{
    void RegisterTypes(IContainerRegistry containerRegistry);
    void OnInitialized(IContainerProvider containerProvider);
}

/// <summary>Prism 8: <c>Prism.Modularity.InitializationMode</c>.</summary>
public enum InitializationMode
{
    WhenAvailable,
    OnDemand,
}

/// <summary>Prism 8: <c>Prism.Modularity.ModuleState</c>.</summary>
public enum ModuleState
{
    NotStarted,
    LoadingTypes,
    ReadyForInitialization,
    Initializing,
    Initialized,
}

/// <summary>Prism 8: <c>Prism.Modularity.IModuleInfo</c>.</summary>
public interface IModuleInfo
{
    Collection<string> DependsOn { get; }
    InitializationMode InitializationMode { get; set; }
    string ModuleName { get; set; }
    string ModuleType { get; set; }
    ModuleState State { get; set; }
}

/// <summary>
/// Prism 8: <c>Prism.Modularity.ModuleInfo</c>, plus a factory: modules are created with a compiled
/// <c>new()</c> instead of <c>Activator.CreateInstance(Type.GetType(ModuleType))</c>.
/// </summary>
public class ModuleInfo : IModuleInfo
{
    public ModuleInfo(string moduleName, Type moduleType, Func<IModule> factory, InitializationMode initializationMode = InitializationMode.WhenAvailable, params string[] dependsOn)
    {
        if (string.IsNullOrEmpty(moduleName)) throw new ArgumentException("A module name is required.", nameof(moduleName));
        ModuleName = moduleName;
        ModuleType = moduleType?.AssemblyQualifiedName ?? throw new ArgumentNullException(nameof(moduleType));
        Factory = factory ?? throw new ArgumentNullException(nameof(factory));
        InitializationMode = initializationMode;
        DependsOn = new Collection<string>(dependsOn?.ToList() ?? new List<string>());
    }

    public Collection<string> DependsOn { get; }
    public InitializationMode InitializationMode { get; set; }
    public string ModuleName { get; set; }
    public string ModuleType { get; set; }
    public ModuleState State { get; set; } = ModuleState.NotStarted;
    public Func<IModule> Factory { get; }

    /// <summary>The module instance once its types are registered.</summary>
    public IModule? Instance { get; internal set; }
}

/// <summary>Prism 8: <c>Prism.Modularity.IModuleCatalog</c> (code-only; no directory/config catalogs).</summary>
public interface IModuleCatalog
{
    IEnumerable<IModuleInfo> Modules { get; }
    IEnumerable<IModuleInfo> GetDependentModules(IModuleInfo moduleInfo);
    IEnumerable<IModuleInfo> CompleteListWithDependencies(IEnumerable<IModuleInfo> modules);
    void Initialize();
    IModuleCatalog AddModule(IModuleInfo moduleInfo);
}

/// <summary>Base class of module errors (Prism 8: <c>ModularityException</c>).</summary>
public class ModularityException : Exception
{
    public ModularityException(string? moduleName, string message, Exception? inner = null) : base(message, inner) => ModuleName = moduleName;
    public string? ModuleName { get; }
}

/// <summary>Prism 8: <c>CyclicDependencyFoundException</c>.</summary>
public sealed class CyclicDependencyFoundException : ModularityException
{
    public CyclicDependencyFoundException(string message) : base(null, message) { }
}

/// <summary>Prism 8: <c>ModuleInitializeException</c>.</summary>
public sealed class ModuleInitializeException : ModularityException
{
    public ModuleInitializeException(string moduleName, Exception inner)
        : base(moduleName, $"Module '{moduleName}' failed to initialize: {inner.Message}", inner) { }
}

/// <summary>Prism 8: <c>Prism.Modularity.ModuleCatalog</c>.</summary>
public class ModuleCatalog : IModuleCatalog
{
    private readonly List<IModuleInfo> _modules = new();
    private bool _validated;

    public IEnumerable<IModuleInfo> Modules => _modules;

    public IModuleCatalog AddModule(IModuleInfo moduleInfo)
    {
        if (moduleInfo is null) throw new ArgumentNullException(nameof(moduleInfo));
        if (_modules.Any(m => m.ModuleName == moduleInfo.ModuleName))
            throw new ModularityException(moduleInfo.ModuleName, $"A module named '{moduleInfo.ModuleName}' is already in the catalog.");
        _modules.Add(moduleInfo);
        _validated = false;
        return this;
    }

    public IEnumerable<IModuleInfo> GetDependentModules(IModuleInfo moduleInfo) =>
        moduleInfo.DependsOn.Select(Get);

    public IEnumerable<IModuleInfo> CompleteListWithDependencies(IEnumerable<IModuleInfo> modules)
    {
        var result = new List<IModuleInfo>();
        foreach (var module in modules) Visit(module, result, new HashSet<string>());
        return result;
    }

    /// <summary>Validates names and dependencies and orders modules so dependencies come first.</summary>
    public virtual void Initialize()
    {
        if (_validated) return;
        foreach (var module in _modules)
            foreach (var dependency in module.DependsOn)
            {
                var target = Get(dependency);
                if (module.InitializationMode == InitializationMode.WhenAvailable && target.InitializationMode == InitializationMode.OnDemand)
                    throw new ModularityException(module.ModuleName, $"Module '{module.ModuleName}' is loaded when available but depends on on-demand module '{dependency}'.");
            }
        var ordered = CompleteListWithDependencies(_modules.ToArray()).ToList();
        _modules.Clear();
        _modules.AddRange(ordered);
        _validated = true;
    }

    private IModuleInfo Get(string moduleName) =>
        _modules.FirstOrDefault(m => m.ModuleName == moduleName)
        ?? throw new ModularityException(moduleName, $"Module '{moduleName}' is not in the catalog (it is a dependency of another module).");

    private void Visit(IModuleInfo module, List<IModuleInfo> result, HashSet<string> path)
    {
        if (result.Contains(module)) return;
        if (!path.Add(module.ModuleName))
            throw new CyclicDependencyFoundException($"Cyclic module dependency: {string.Join(" → ", path)} → {module.ModuleName}.");
        foreach (var dependency in module.DependsOn) Visit(Get(dependency), result, path);
        path.Remove(module.ModuleName);
        result.Add(module);
    }
}

/// <summary>Prism 8: <c>ModuleCatalogExtensions</c>.</summary>
public static class ModuleCatalogExtensions
{
    public static IModuleCatalog AddModule<T>(this IModuleCatalog catalog, InitializationMode mode = InitializationMode.WhenAvailable)
        where T : IModule, new()
        => catalog.AddModule<T>(typeof(T).Name, mode);

    public static IModuleCatalog AddModule<T>(this IModuleCatalog catalog, string name, InitializationMode mode = InitializationMode.WhenAvailable, params string[] dependsOn)
        where T : IModule, new()
        => catalog.AddModule(new ModuleInfo(name, typeof(T), static () => new T(), mode, dependsOn));

    public static IModuleCatalog AddModule<T>(this IModuleCatalog catalog, string name, params string[] dependsOn)
        where T : IModule, new()
        => catalog.AddModule<T>(name, InitializationMode.WhenAvailable, dependsOn);
}

public class LoadModuleCompletedEventArgs : EventArgs
{
    public LoadModuleCompletedEventArgs(IModuleInfo moduleInfo, Exception? error)
    {
        ModuleInfo = moduleInfo;
        Error = error;
    }
    public IModuleInfo ModuleInfo { get; }
    public Exception? Error { get; }
    public bool IsErrorHandled { get; set; }
}

/// <summary>Prism 8: <c>Prism.Modularity.IModuleManager</c>.</summary>
public interface IModuleManager
{
    IEnumerable<IModuleInfo> Modules { get; }
    /// <summary>Initializes every <see cref="InitializationMode.WhenAvailable"/> module.</summary>
    void Run();
    /// <summary>Initializes an on-demand module (and its dependencies).</summary>
    void LoadModule(string moduleName);
    event EventHandler<LoadModuleCompletedEventArgs>? LoadModuleCompleted;
}

/// <summary>
/// Two-phase module lifecycle for Microsoft DI, which cannot register types after the provider is built:
/// <see cref="RegisterModuleTypes"/> (called by the bootstrapper before the container is finalized)
/// creates every module and runs <see cref="IModule.RegisterTypes"/> — including on-demand modules;
/// <see cref="Run"/> and <see cref="LoadModule"/> then run <see cref="IModule.OnInitialized"/>.
/// Prism with Unity registers on-demand module types only when they load; that ordering is the one
/// behavioural difference.
/// </summary>
public class ModuleManager : IModuleManager
{
    private readonly IModuleCatalog _catalog;
    private readonly IContainerProvider _container;

    public ModuleManager(IModuleCatalog catalog, IContainerProvider container)
    {
        _catalog = catalog;
        _container = container;
    }

    public IEnumerable<IModuleInfo> Modules => _catalog.Modules;

    public event EventHandler<LoadModuleCompletedEventArgs>? LoadModuleCompleted;

    /// <summary>Creates all catalog modules and registers their types. Call before the container is finalized.</summary>
    public static void RegisterModuleTypes(IModuleCatalog catalog, IContainerRegistry registry)
    {
        catalog.Initialize();
        foreach (var info in catalog.Modules)
        {
            if (info.State != ModuleState.NotStarted) continue;
            if (info is not ModuleInfo module)
                throw new ModularityException(info.ModuleName, $"Module '{info.ModuleName}' must be added with AddModule<T>() so it can be created without reflection.");
            module.State = ModuleState.LoadingTypes;
            try
            {
                module.Instance = module.Factory();
                module.Instance.RegisterTypes(registry);
            }
            catch (Exception error)
            {
                throw new ModuleInitializeException(module.ModuleName, error);
            }
            module.State = ModuleState.ReadyForInitialization;
        }
    }

    public void Run()
    {
        foreach (var module in _catalog.Modules.Where(m => m.InitializationMode == InitializationMode.WhenAvailable).ToArray())
            Initialize(module);
    }

    public void LoadModule(string moduleName)
    {
        var module = _catalog.Modules.FirstOrDefault(m => m.ModuleName == moduleName)
            ?? throw new ModularityException(moduleName, $"Module '{moduleName}' is not in the catalog.");
        foreach (var dependency in _catalog.CompleteListWithDependencies(new[] { module })) Initialize(dependency);
    }

    private void Initialize(IModuleInfo info)
    {
        if (info.State == ModuleState.Initialized) return;
        if (info is not ModuleInfo { Instance: { } instance } module || info.State != ModuleState.ReadyForInitialization)
            throw new ModularityException(info.ModuleName, $"Module '{info.ModuleName}' was added after the container was built; add modules in ConfigureModuleCatalog.");
        foreach (var dependency in _catalog.GetDependentModules(info)) Initialize(dependency);
        module.State = ModuleState.Initializing;
        Exception? failure = null;
        try
        {
            instance.OnInitialized(_container);
            module.State = ModuleState.Initialized;
        }
        catch (Exception error)
        {
            module.State = ModuleState.ReadyForInitialization;
            failure = new ModuleInitializeException(module.ModuleName, error);
        }
        var args = new LoadModuleCompletedEventArgs(module, failure);
        LoadModuleCompleted?.Invoke(this, args);
        if (failure is not null && !args.IsErrorHandled) throw failure;
    }
}
