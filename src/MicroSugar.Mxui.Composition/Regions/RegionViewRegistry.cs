using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Mvvm;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>View discovery: views that are added to a region as soon as it exists (Prism 8: <c>IRegionViewRegistry</c>).</summary>
public interface IRegionViewRegistry
{
    event EventHandler<ViewRegisteredEventArgs>? ContentRegistered;
    IEnumerable<object> GetContents(string regionName);
    void RegisterViewWithRegion(string regionName, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type viewType);
    void RegisterViewWithRegion(string regionName, string targetName);
    void RegisterViewWithRegion(string regionName, Func<object> getContentDelegate);
    void RegisterViewWithRegion(string regionName, Func<IContainerProvider, object> getContentDelegate);
    /// <summary>Creates the view registered for navigation as <paramref name="targetName"/>, with its view model.</summary>
    object CreateNavigationTarget(string targetName);
}

public class ViewRegisteredEventArgs : EventArgs
{
    public ViewRegisteredEventArgs(string regionName, Func<object> getView)
    {
        RegionName = regionName;
        GetView = getView;
    }
    public string RegionName { get; }
    public Func<object> GetView { get; }
}

/// <summary>Default <see cref="IRegionViewRegistry"/>; views are created through the container and auto-wired.</summary>
public class RegionViewRegistry : IRegionViewRegistry
{
    private readonly IContainerProvider _container;
    private readonly ViewRegistry _views;
    private readonly IViewModelBinder _binder;
    private readonly List<(string RegionName, Func<object> Create)> _registrations = new();

    public RegionViewRegistry(IContainerProvider container, ViewRegistry views, IViewModelBinder binder)
    {
        _container = container;
        _views = views;
        _binder = binder;
    }

    public event EventHandler<ViewRegisteredEventArgs>? ContentRegistered;

    public IEnumerable<object> GetContents(string regionName) =>
        _registrations.Where(r => r.RegionName == regionName).Select(r => r.Create()).ToArray();

    public void RegisterViewWithRegion(string regionName, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type viewType)
        => Register(regionName, () => AutoWire(_container.Resolve(viewType)));

    public void RegisterViewWithRegion(string regionName, string targetName)
        => Register(regionName, () => CreateNavigationTarget(targetName));

    public void RegisterViewWithRegion(string regionName, Func<object> getContentDelegate)
        => Register(regionName, () => AutoWire(getContentDelegate()));

    public void RegisterViewWithRegion(string regionName, Func<IContainerProvider, object> getContentDelegate)
        => Register(regionName, () => AutoWire(getContentDelegate(_container)));

    public object CreateNavigationTarget(string targetName)
    {
        if (!_views.TryGet(ViewKind.Navigation, targetName, out var registration))
            throw new InvalidOperationException($"No view is registered for navigation with the name '{targetName}'. Register it with RegisterForNavigation<TView, TViewModel>(\"{targetName}\").");
        return ViewRegistry.CreateView(registration, _container, _binder);
    }

    private void Register(string regionName, Func<object> create)
    {
        if (string.IsNullOrEmpty(regionName)) throw new ArgumentException("A region name is required.", nameof(regionName));
        _registrations.Add((regionName, create));
        ContentRegistered?.Invoke(this, new ViewRegisteredEventArgs(regionName, create));
    }

    private object AutoWire(object view)
    {
        if (_binder.GetDataContext(view) is null) ViewModelLocationProvider.AutoWireViewModelChanged(view, _binder.SetDataContext);
        return view;
    }
}
