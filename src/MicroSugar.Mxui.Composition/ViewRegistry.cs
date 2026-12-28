using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Mvvm;

namespace MicroSugar.Mxui.Composition;

/// <summary>What a registered view is used for.</summary>
public enum ViewKind
{
    Dialog,
    Navigation,
}

/// <summary>
/// One registered view: created through the container, optionally paired with a view model.
/// Produced by <c>RegisterDialog</c> / <c>RegisterForNavigation</c>; this explicit table replaces
/// Prism's name-convention lookups so nothing is found by reflection.
/// </summary>
public sealed class ViewRegistration
{
    public ViewRegistration(ViewKind kind, string name, Type viewType, Func<IContainerProvider, object> viewFactory,
        Type? viewModelType = null, Func<IContainerProvider, object>? viewModelFactory = null, string? windowName = null)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("A view registration needs a name.", nameof(name));
        Kind = kind;
        Name = name;
        ViewType = viewType ?? throw new ArgumentNullException(nameof(viewType));
        ViewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
        ViewModelType = viewModelType;
        ViewModelFactory = viewModelFactory;
        WindowName = windowName;
    }

    public ViewKind Kind { get; }
    public string Name { get; }
    public Type ViewType { get; }
    public Type? ViewModelType { get; }
    /// <summary>Dialogs only: the dialog window used when the caller passes no window name.</summary>
    public string? WindowName { get; }
    public Func<IContainerProvider, object> ViewFactory { get; }
    public Func<IContainerProvider, object>? ViewModelFactory { get; }
}

/// <summary>Implemented by containers that own a <see cref="ViewRegistry"/> (used by the registration extensions).</summary>
public interface IViewRegistryProvider
{
    ViewRegistry Views { get; }
}

/// <summary>Name → view table for dialogs and navigation targets.</summary>
public sealed class ViewRegistry
{
    private readonly Dictionary<(ViewKind, string), ViewRegistration> _registrations = new();
    private readonly object _gate = new();

    /// <summary>Adds or replaces a registration (the last registration of a name wins, as with Prism).</summary>
    public void Add(ViewRegistration registration)
    {
        if (registration is null) throw new ArgumentNullException(nameof(registration));
        lock (_gate) _registrations[(registration.Kind, registration.Name)] = registration;
    }

    public bool TryGet(ViewKind kind, string name, out ViewRegistration registration)
    {
        lock (_gate) return _registrations.TryGetValue((kind, name), out registration!);
    }

    public IReadOnlyList<ViewRegistration> GetAll(ViewKind kind)
    {
        lock (_gate) return _registrations.Values.Where(r => r.Kind == kind).ToArray();
    }

    /// <summary>
    /// Creates the view for <paramref name="registration"/> and wires its view model: a registered view
    /// model is resolved and set as the data context; otherwise, when the view has no data context yet,
    /// <see cref="ViewModelLocationProvider"/> mappings are applied (Prism's dialog auto-wiring).
    /// </summary>
    public static object CreateView(ViewRegistration registration, IContainerProvider container, IViewModelBinder binder)
    {
        var view = registration.ViewFactory(container);
        if (registration.ViewModelFactory is { } createViewModel)
            binder.SetDataContext(view, createViewModel(container));
        else if (binder.GetDataContext(view) is null)
            ViewModelLocationProvider.AutoWireViewModelChanged(view, binder.SetDataContext);
        return view;
    }
}

/// <summary>Reads and writes a view's data context; supplied by each UI adapter.</summary>
public interface IViewModelBinder
{
    object? GetDataContext(object view);
    void SetDataContext(object view, object? dataContext);
}

/// <summary>A view type that exposes its data context directly (used by the default binder and tests).</summary>
public interface IDataContextHost
{
    object? DataContext { get; set; }
}

/// <summary>
/// Fallback binder: uses <see cref="IDataContextHost"/> when the view implements it, otherwise keeps
/// the association in a weak side table.
/// </summary>
public sealed class DefaultViewModelBinder : IViewModelBinder
{
    private readonly ConditionalWeakTable<object, StrongBox<object?>> _contexts = new();

    public object? GetDataContext(object view) => view switch
    {
        IDataContextHost host => host.DataContext,
        _ => _contexts.TryGetValue(view, out var box) ? box.Value : null,
    };

    public void SetDataContext(object view, object? dataContext)
    {
        if (view is IDataContextHost host) { host.DataContext = dataContext; return; }
        _contexts.AddOrUpdate(view, new StrongBox<object?>(dataContext));
    }
}

/// <summary>Helpers that run an action on a view and on its view model (Prism: <c>MvvmHelpers</c>).</summary>
public static class MvvmHelpers
{
    /// <summary>Runs <paramref name="action"/> on the view when it is a <typeparamref name="T"/>, then on its data context.</summary>
    public static void ViewAndViewModelAction<T>(IViewModelBinder binder, object? view, Action<T> action) where T : class
    {
        if (view is null) return;
        if (view is T element) action(element);
        if (binder.GetDataContext(view) is T viewModel && !ReferenceEquals(viewModel, view)) action(viewModel);
    }

    /// <summary>The first of view / view model implementing <typeparamref name="T"/> (view model first).</summary>
    public static T? GetImplementerFromViewOrViewModel<T>(IViewModelBinder binder, object? view) where T : class
    {
        if (view is null) return null;
        return binder.GetDataContext(view) as T ?? view as T;
    }
}
