using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>Read-only, observable view list (Prism 8: <c>IViewsCollection</c>).</summary>
public interface IViewsCollection : IEnumerable<object>, INotifyCollectionChanged
{
    bool Contains(object value);
}

/// <summary>Prism 8: <c>Prism.Regions.IRegion</c> (navigation journal and region-manager scopes omitted).</summary>
public interface IRegion : INotifyPropertyChanged
{
    IViewsCollection Views { get; }
    IViewsCollection ActiveViews { get; }
    object? Context { get; set; }
    string Name { get; set; }
    IRegionManager? RegionManager { get; set; }
    IRegionNavigationService NavigationService { get; set; }

    IRegionManager? Add(object view);
    IRegionManager? Add(object view, string? viewName);
    void Remove(object view);
    void RemoveAll();
    void Activate(object view);
    void Deactivate(object view);
    object? GetView(string viewName);
    void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters);
}

internal sealed class ViewsCollection : IViewsCollection
{
    private readonly ObservableCollection<object> _items;

    public ViewsCollection(ObservableCollection<object> items)
    {
        _items = items;
        _items.CollectionChanged += (_, e) => CollectionChanged?.Invoke(this, e);
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public bool Contains(object value) => _items.Contains(value);
    public IEnumerator<object> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A region where any number of views can be active (Prism 8: <c>Region</c> / <c>AllActiveRegion</c> base).
/// </summary>
public class Region : IRegion
{
    private readonly ObservableCollection<object> _views = new();
    private readonly ObservableCollection<object> _activeViews = new();
    private readonly Dictionary<object, string> _viewNames = new(ReferenceEqualityComparer.Instance);
    private string? _name;
    private object? _context;
    private IRegionNavigationService? _navigationService;

    public Region()
    {
        Views = new ViewsCollection(_views);
        ActiveViews = new ViewsCollection(_activeViews);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IViewsCollection Views { get; }
    public IViewsCollection ActiveViews { get; }

    public string Name
    {
        get => _name ?? string.Empty;
        set
        {
            if (_name is not null && _name != value)
                throw new InvalidOperationException($"The region name is already '{_name}' and cannot be changed to '{value}'.");
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("A region name cannot be empty.", nameof(value));
            _name = value;
            OnPropertyChanged(nameof(Name));
        }
    }

    public object? Context
    {
        get => _context;
        set { if (!Equals(_context, value)) { _context = value; OnPropertyChanged(nameof(Context)); } }
    }

    public IRegionManager? RegionManager { get; set; }

    /// <summary>Created on first use from <see cref="ContainerLocator"/> (as in Prism) unless set explicitly.</summary>
    public IRegionNavigationService NavigationService
    {
        get
        {
            if (_navigationService is null)
            {
                var service = ContainerLocator.Container.Resolve<IRegionNavigationService>();
                service.Region = this;
                _navigationService = service;
            }
            return _navigationService;
        }
        set
        {
            _navigationService = value;
            if (value is not null) value.Region = this;
        }
    }

    public IRegionManager? Add(object view) => Add(view, null);

    public virtual IRegionManager? Add(object view, string? viewName)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (_views.Contains(view)) throw new InvalidOperationException($"Region '{Name}' already contains this view.");
        if (!string.IsNullOrEmpty(viewName))
        {
            if (_viewNames.ContainsValue(viewName!)) throw new InvalidOperationException($"Region '{Name}' already contains a view named '{viewName}'.");
            _viewNames[view] = viewName!;
        }
        _views.Add(view);
        return RegionManager;
    }

    public virtual void Remove(object view)
    {
        if (!_views.Contains(view)) throw new ArgumentException($"Region '{Name}' does not contain this view.", nameof(view));
        _activeViews.Remove(view);
        _viewNames.Remove(view);
        _views.Remove(view);
    }

    public void RemoveAll()
    {
        foreach (var view in _views.ToArray()) Remove(view);
    }

    public virtual void Activate(object view)
    {
        if (!_views.Contains(view)) throw new ArgumentException($"Region '{Name}' does not contain this view.", nameof(view));
        if (!_activeViews.Contains(view)) _activeViews.Add(view);
    }

    public virtual void Deactivate(object view)
    {
        if (!_views.Contains(view)) throw new ArgumentException($"Region '{Name}' does not contain this view.", nameof(view));
        _activeViews.Remove(view);
    }

    public object? GetView(string viewName)
    {
        foreach (var pair in _viewNames)
            if (pair.Value == viewName) return pair.Key;
        return null;
    }

    public void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters)
        => NavigationService.RequestNavigate(target, navigationCallback, navigationParameters);

    protected void OnPropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Every added view stays active (Prism 8: <c>AllActiveRegion</c>).</summary>
public class AllActiveRegion : Region
{
    public override IRegionManager? Add(object view, string? viewName)
    {
        var manager = base.Add(view, viewName);
        base.Activate(view);
        return manager;
    }

    public override void Deactivate(object view) =>
        throw new InvalidOperationException("Views in an AllActiveRegion cannot be deactivated.");
}

/// <summary>At most one active view; activating another deactivates the current one (Prism 8: <c>SingleActiveRegion</c>).</summary>
public class SingleActiveRegion : Region
{
    public override void Activate(object view)
    {
        var current = ActiveViews.FirstOrDefault();
        if (current is not null && !ReferenceEquals(current, view)) Deactivate(current);
        base.Activate(view);
    }
}
