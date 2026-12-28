using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Mvvm;

/// <summary>
/// View → view model table behind <c>ViewModelLocator.AutoWireViewModel</c>
/// (Prism 8: <c>Prism.Mvvm.ViewModelLocationProvider</c>).
/// <para>
/// Difference from Prism: there is no naming-convention fallback (<c>Views.X</c> → <c>ViewModels.XViewModel</c>),
/// because that needs <c>Type.GetType</c> on strings and breaks under trimming/NativeAOT. Every auto-wired view
/// needs an explicit mapping; <c>RegisterDialog&lt;TView, TViewModel&gt;</c> and
/// <c>RegisterForNavigation&lt;TView, TViewModel&gt;</c> add one automatically.
/// </para>
/// </summary>
public static class ViewModelLocationProvider
{
    private static readonly Dictionary<Type, Func<object>> _factories = new();
    private static readonly object _gate = new();

    /// <summary>Maps <typeparamref name="TView"/> to <typeparamref name="TViewModel"/>, resolved from <see cref="ContainerLocator"/>.</summary>
    public static void Register<TView, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TViewModel>()
        => Register(typeof(TView), () => ContainerLocator.Container.Resolve<TViewModel>()!);

    /// <summary>Maps <typeparamref name="TView"/> to a view model factory.</summary>
    public static void Register<TView>(Func<object> factory) => Register(typeof(TView), factory);

    /// <summary>Maps a view type to a view model factory.</summary>
    public static void Register(Type viewType, Func<object> factory)
    {
        if (viewType is null) throw new ArgumentNullException(nameof(viewType));
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        lock (_gate) _factories[viewType] = factory;
    }

    /// <summary>True when a mapping exists for <paramref name="viewType"/> or one of its base types.</summary>
    public static bool IsRegistered(Type viewType) => Find(viewType) is not null;

    /// <summary>
    /// Creates the mapped view model for <paramref name="view"/> and passes it to <paramref name="setDataContextCallback"/>.
    /// Does nothing when no mapping exists.
    /// </summary>
    public static void AutoWireViewModelChanged(object view, Action<object, object> setDataContextCallback)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (Find(view.GetType()) is { } factory) setDataContextCallback(view, factory());
    }

    /// <summary>Removes all mappings (tests / restarting the application).</summary>
    public static void Reset()
    {
        lock (_gate) _factories.Clear();
    }

    private static Func<object>? Find(Type? type)
    {
        lock (_gate)
        {
            for (; type is not null; type = type.BaseType)
                if (_factories.TryGetValue(type, out var factory)) return factory;
        }
        return null;
    }
}
