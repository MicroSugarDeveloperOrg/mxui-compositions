using System.Collections;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>Prism 8: <c>Prism.Regions.IRegionCollection</c>.</summary>
public interface IRegionCollection : IEnumerable<IRegion>, INotifyCollectionChanged
{
    IRegion this[string regionName] { get; }
    void Add(IRegion region);
    void Add(string regionName, IRegion region);
    bool Remove(string regionName);
    bool ContainsRegionWithName(string regionName);
}

/// <summary>Prism 8: <c>Prism.Regions.IRegionManager</c> (scoped region managers omitted).</summary>
public interface IRegionManager
{
    IRegionCollection Regions { get; }
    IRegionManager CreateRegionManager();
    IRegionManager AddToRegion(string regionName, object view);
    IRegionManager AddToRegion(string regionName, string targetName);
    IRegionManager RegisterViewWithRegion(string regionName, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type viewType);
    IRegionManager RegisterViewWithRegion(string regionName, string targetName);
    IRegionManager RegisterViewWithRegion(string regionName, Func<object> getContentDelegate);
    IRegionManager RegisterViewWithRegion(string regionName, Func<IContainerProvider, object> getContentDelegate);
    void RequestNavigate(string regionName, Uri source, Action<NavigationResult> navigationCallback);
    void RequestNavigate(string regionName, Uri source);
    void RequestNavigate(string regionName, string source, Action<NavigationResult> navigationCallback);
    void RequestNavigate(string regionName, string source);
    void RequestNavigate(string regionName, Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters);
    void RequestNavigate(string regionName, string target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters);
    void RequestNavigate(string regionName, Uri target, INavigationParameters? navigationParameters);
    void RequestNavigate(string regionName, string target, INavigationParameters? navigationParameters);
}

internal sealed class RegionCollection : IRegionCollection
{
    private readonly List<IRegion> _regions = new();
    private readonly IRegionManager _owner;

    public RegionCollection(IRegionManager owner) => _owner = owner;

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public IRegion this[string regionName] =>
        Find(regionName) ?? throw new KeyNotFoundException($"The region manager does not contain the region '{regionName}'.");

    public void Add(IRegion region)
    {
        if (region is null) throw new ArgumentNullException(nameof(region));
        if (string.IsNullOrEmpty(region.Name)) throw new InvalidOperationException("A region must have a name before it is added to a region manager.");
        if (Find(region.Name) is not null) throw new ArgumentException($"Region '{region.Name}' is already registered with this region manager.", nameof(region));
        _regions.Add(region);
        region.RegionManager = _owner;
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, region, _regions.Count - 1));
    }

    public void Add(string regionName, IRegion region)
    {
        if (region is null) throw new ArgumentNullException(nameof(region));
        if (string.IsNullOrEmpty(region.Name) || region.Name != regionName) region.Name = regionName;
        Add(region);
    }

    public bool Remove(string regionName)
    {
        var region = Find(regionName);
        if (region is null) return false;
        var index = _regions.IndexOf(region);
        _regions.RemoveAt(index);
        region.RegionManager = null;
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, region, index));
        return true;
    }

    public bool ContainsRegionWithName(string regionName) => Find(regionName) is not null;

    public IEnumerator<IRegion> GetEnumerator() => _regions.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private IRegion? Find(string regionName) => _regions.FirstOrDefault(r => r.Name == regionName);
}

/// <summary>
/// Prism 8: <c>Prism.Regions.RegionManager</c>. Besides the instance API it carries the static
/// <see cref="SetRegionName"/> used by views to declare regions: the UI adapter registered for the
/// target's type (see <see cref="RegionAdapterMappings"/>) creates the region and adds it to the
/// application's region manager. Targets declared before the container is built are kept until
/// <see cref="UpdateRegions"/> runs (the bootstrapper calls it after creating the shell).
/// </summary>
public class RegionManager : IRegionManager
{
    private static ConditionalWeakTable<object, string> _regionNames = new();
    private static ConditionalWeakTable<object, IRegion> _createdRegions = new();
    private static readonly List<WeakReference<object>> _pendingTargets = new();

    private readonly IRegionViewRegistry? _regionViewRegistry;
    private readonly RegionCollection _regions;

    public RegionManager() : this(null) { }

    public RegionManager(IRegionViewRegistry? regionViewRegistry)
    {
        _regionViewRegistry = regionViewRegistry;
        _regions = new RegionCollection(this);
        _regions.CollectionChanged += OnRegionsChanged;
        if (_regionViewRegistry is not null) _regionViewRegistry.ContentRegistered += OnContentRegistered;
    }

    public IRegionCollection Regions => _regions;

    public IRegionManager CreateRegionManager() => new RegionManager(_regionViewRegistry);

    // ------------------------------------------------------------------ static region declaration

    /// <summary>Declares <paramref name="regionTarget"/> (a UI container) as the region <paramref name="regionName"/>.</summary>
    public static void SetRegionName(object regionTarget, string regionName)
    {
        if (regionTarget is null) throw new ArgumentNullException(nameof(regionTarget));
        if (string.IsNullOrEmpty(regionName)) throw new ArgumentException("A region name is required.", nameof(regionName));
        lock (_pendingTargets)
        {
            _regionNames.AddOrUpdate(regionTarget, regionName);
            if (!TryCreateRegion(regionTarget, regionName)) _pendingTargets.Add(new WeakReference<object>(regionTarget));
        }
    }

    public static string? GetRegionName(object regionTarget) =>
        regionTarget is not null && _regionNames.TryGetValue(regionTarget, out var name) ? name : null;

    /// <summary>The region created for <paramref name="regionTarget"/>, if any.</summary>
    public static IRegion? GetRegion(object regionTarget) =>
        regionTarget is not null && _createdRegions.TryGetValue(regionTarget, out var region) ? region : null;

    /// <summary>Creates regions for targets declared before the container was ready.</summary>
    public static void UpdateRegions()
    {
        lock (_pendingTargets)
        {
            for (var i = _pendingTargets.Count - 1; i >= 0; i--)
            {
                if (!_pendingTargets[i].TryGetTarget(out var target)) { _pendingTargets.RemoveAt(i); continue; }
                if (_regionNames.TryGetValue(target, out var name) && TryCreateRegion(target, name)) _pendingTargets.RemoveAt(i);
            }
        }
    }

    /// <summary>Forgets all declared region targets (tests / restarting the application).</summary>
    internal static void ResetDeclaredRegions()
    {
        lock (_pendingTargets)
        {
            _pendingTargets.Clear();
            _regionNames = new ConditionalWeakTable<object, string>();
            _createdRegions = new ConditionalWeakTable<object, IRegion>();
        }
    }

    private static bool TryCreateRegion(object target, string regionName)
    {
        if (_createdRegions.TryGetValue(target, out var existing))
        {
            if (existing.Name == regionName) return true;
            throw new InvalidOperationException($"This element already hosts region '{existing.Name}'; it cannot be renamed to '{regionName}'.");
        }
        if (!ContainerLocator.IsSet || !ContainerLocator.Current.IsFinalized) return false;
        var container = ContainerLocator.Container;
        var manager = container.Resolve<IRegionManager>();
        var adapter = container.Resolve<RegionAdapterMappings>().GetMapping(target.GetType());
        var region = adapter.Initialize(target, regionName);
        manager.Regions.Add(region);
        _createdRegions.AddOrUpdate(target, region);
        return true;
    }

    // ------------------------------------------------------------------ views

    public IRegionManager AddToRegion(string regionName, object view)
    {
        if (!Regions.ContainsRegionWithName(regionName))
            throw new ArgumentException($"The region manager does not contain the region '{regionName}'.", nameof(regionName));
        Regions[regionName].Add(view);
        return this;
    }

    public IRegionManager AddToRegion(string regionName, string targetName)
    {
        var view = RequireViewRegistry().CreateNavigationTarget(targetName);
        return AddToRegion(regionName, view);
    }

    public IRegionManager RegisterViewWithRegion(string regionName, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type viewType)
    { RequireViewRegistry().RegisterViewWithRegion(regionName, viewType); return this; }

    public IRegionManager RegisterViewWithRegion(string regionName, string targetName)
    { RequireViewRegistry().RegisterViewWithRegion(regionName, targetName); return this; }

    public IRegionManager RegisterViewWithRegion(string regionName, Func<object> getContentDelegate)
    { RequireViewRegistry().RegisterViewWithRegion(regionName, getContentDelegate); return this; }

    public IRegionManager RegisterViewWithRegion(string regionName, Func<IContainerProvider, object> getContentDelegate)
    { RequireViewRegistry().RegisterViewWithRegion(regionName, getContentDelegate); return this; }

    private IRegionViewRegistry RequireViewRegistry() =>
        _regionViewRegistry ?? throw new InvalidOperationException("This region manager was created without an IRegionViewRegistry.");

    private void OnRegionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _regionViewRegistry is null || e.NewItems is null) return;
        foreach (IRegion region in e.NewItems)
            foreach (var view in _regionViewRegistry.GetContents(region.Name))
                if (!region.Views.Contains(view)) region.Add(view);
    }

    private void OnContentRegistered(object? sender, ViewRegisteredEventArgs e)
    {
        if (!Regions.ContainsRegionWithName(e.RegionName)) return;
        var region = Regions[e.RegionName];
        var view = e.GetView();
        if (!region.Views.Contains(view)) region.Add(view);
    }

    // ------------------------------------------------------------------ navigation

    public void RequestNavigate(string regionName, Uri source, Action<NavigationResult> navigationCallback)
        => RequestNavigate(regionName, source, navigationCallback, null);

    public void RequestNavigate(string regionName, Uri source)
        => RequestNavigate(regionName, source, static _ => { }, null);

    public void RequestNavigate(string regionName, string source, Action<NavigationResult> navigationCallback)
        => RequestNavigate(regionName, UriParsing.Parse(source), navigationCallback, null);

    public void RequestNavigate(string regionName, string source)
        => RequestNavigate(regionName, UriParsing.Parse(source), static _ => { }, null);

    public void RequestNavigate(string regionName, string target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters)
        => RequestNavigate(regionName, UriParsing.Parse(target), navigationCallback, navigationParameters);

    public void RequestNavigate(string regionName, Uri target, INavigationParameters? navigationParameters)
        => RequestNavigate(regionName, target, static _ => { }, navigationParameters);

    public void RequestNavigate(string regionName, string target, INavigationParameters? navigationParameters)
        => RequestNavigate(regionName, UriParsing.Parse(target), static _ => { }, navigationParameters);

    /// <summary>
    /// Navigates the named region. As in Prism, a missing region does not throw: the callback receives
    /// <c>Result == false</c> (here with an <see cref="NavigationResult.Error"/> naming the region).
    /// </summary>
    public void RequestNavigate(string regionName, Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters)
    {
        if (navigationCallback is null) throw new ArgumentNullException(nameof(navigationCallback));
        if (Regions.ContainsRegionWithName(regionName))
        {
            Regions[regionName].RequestNavigate(target, navigationCallback, navigationParameters);
            return;
        }
        navigationCallback(new NavigationResult(new NavigationContext(null, target, navigationParameters),
            new InvalidOperationException($"The region manager does not contain the region '{regionName}'.")));
    }
}

/// <summary>Generic overloads (Prism 8: <c>RegionManager</c> extension methods).</summary>
public static class RegionManagerExtensions
{
    public static IRegionManager RegisterViewWithRegion<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView>(this IRegionManager regionManager, string regionName)
        => regionManager.RegisterViewWithRegion(regionName, typeof(TView));

    /// <summary>Navigates and completes with the result (convenience for async code).</summary>
    public static Task<NavigationResult> RequestNavigateAsync(this IRegionManager regionManager, string regionName, string target, INavigationParameters? navigationParameters = null)
    {
        var completion = new TaskCompletionSource<NavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        regionManager.RequestNavigate(regionName, target, result => completion.TrySetResult(result), navigationParameters);
        return completion.Task;
    }
}
