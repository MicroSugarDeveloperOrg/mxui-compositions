using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>Turns a UI container into a region (Prism 8: <c>IRegionAdapter</c>).</summary>
public interface IRegionAdapter
{
    IRegion Initialize(object regionTarget, string regionName);
}

/// <summary>Prism 8: <c>RegionAdapterBase&lt;T&gt;</c>.</summary>
public abstract class RegionAdapterBase<T> : IRegionAdapter where T : class
{
    public IRegion Initialize(T regionTarget, string regionName)
    {
        if (regionTarget is null) throw new ArgumentNullException(nameof(regionTarget));
        var region = CreateRegion();
        region.Name = regionName;
        Adapt(region, regionTarget);
        AttachBehaviors(region, regionTarget);
        return region;
    }

    IRegion IRegionAdapter.Initialize(object regionTarget, string regionName) =>
        Initialize(regionTarget as T ?? throw new ArgumentException($"Expected a {typeof(T).Name}, got {regionTarget?.GetType().Name ?? "null"}.", nameof(regionTarget)), regionName);

    protected abstract IRegion CreateRegion();
    protected abstract void Adapt(IRegion region, T regionTarget);
    protected virtual void AttachBehaviors(IRegion region, T regionTarget) { }
}

/// <summary>
/// Single-content region (Prism 8: <c>ContentControlRegionAdapter</c> logic, UI-agnostic):
/// a <see cref="SingleActiveRegion"/> whose active view is shown in the target, and whose first
/// added view is activated when nothing is active yet.
/// </summary>
public abstract class ContentRegionAdapterBase<T> : RegionAdapterBase<T> where T : class
{
    protected override IRegion CreateRegion() => new SingleActiveRegion();

    protected override void Adapt(IRegion region, T regionTarget)
    {
        region.ActiveViews.CollectionChanged += (_, _) => SetContent(regionTarget, region.ActiveViews.FirstOrDefault());
        region.Views.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && !region.ActiveViews.Any() && e.NewItems is { Count: > 0 } items && items[0] is { } first)
                region.Activate(first);
        };
    }

    /// <summary>Shows <paramref name="content"/> (null clears) in the target container.</summary>
    protected abstract void SetContent(T regionTarget, object? content);
}

/// <summary>Container type → region adapter (Prism 8: <c>RegionAdapterMappings</c>); base types match too.</summary>
public class RegionAdapterMappings
{
    private readonly Dictionary<Type, IRegionAdapter> _mappings = new();

    public void RegisterMapping(Type controlType, IRegionAdapter adapter)
    {
        if (controlType is null) throw new ArgumentNullException(nameof(controlType));
        if (adapter is null) throw new ArgumentNullException(nameof(adapter));
        _mappings[controlType] = adapter;
    }

    public void RegisterMapping<TControl>(IRegionAdapter adapter) => RegisterMapping(typeof(TControl), adapter);

    /// <summary>Resolves <typeparamref name="TAdapter"/> from the container.</summary>
    public void RegisterMapping<TControl, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TAdapter>() where TAdapter : IRegionAdapter
        => RegisterMapping(typeof(TControl), ContainerLocator.Container.Resolve<TAdapter>());

    public IRegionAdapter GetMapping(Type controlType)
    {
        for (var type = controlType; type is not null; type = type.BaseType)
            if (_mappings.TryGetValue(type, out var adapter)) return adapter;
        throw new KeyNotFoundException($"No region adapter is registered for '{controlType.FullName}'. Register one in ConfigureRegionAdapterMappings.");
    }

    public IRegionAdapter GetMapping<T>() => GetMapping(typeof(T));
}
