using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>
/// Dialog and navigation registrations (Prism 8: the <c>RegisterDialog</c> / <c>RegisterDialogWindow</c> /
/// <c>RegisterForNavigation</c> extensions). Each registration is explicit: view and view model types are
/// registered as transients and recorded in the container's <see cref="ViewRegistry"/>; nothing is looked
/// up by naming convention.
/// </summary>
public static class ViewRegistrationExtensions
{
    /// <summary>Registers a dialog view whose view model is supplied by the view itself (or by <c>ViewModelLocator</c>).</summary>
    public static IContainerRegistry RegisterDialog<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView>(this IContainerRegistry registry, string? name = null)
    {
        registry.Register<TView>();
        GetViews(registry).Add(new ViewRegistration(ViewKind.Dialog, NameOf<TView>(name), typeof(TView), c => c.Resolve<TView>()!));
        return registry;
    }

    /// <summary>Registers a dialog view and its <see cref="IDialogAware"/> view model.</summary>
    public static IContainerRegistry RegisterDialog<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TViewModel>(this IContainerRegistry registry, string? name = null)
        where TViewModel : IDialogAware
        => RegisterDialog<TView, TViewModel>(registry, name, null);

    /// <summary>Registers a dialog that, unless the caller names another window, opens in <paramref name="windowName"/>
    /// (for example the overlay or the native window host).</summary>
    public static IContainerRegistry RegisterDialog<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TViewModel>(this IContainerRegistry registry, string? name, string? windowName)
        where TViewModel : IDialogAware
    {
        registry.Register<TView>();
        if (!registry.IsRegistered(typeof(TViewModel))) registry.Register<TViewModel>();
        ViewModelLocationProvider.Register<TView, TViewModel>();
        GetViews(registry).Add(new ViewRegistration(ViewKind.Dialog, NameOf<TView>(name), typeof(TView), c => c.Resolve<TView>()!,
            typeof(TViewModel), c => c.Resolve<TViewModel>()!, windowName));
        return registry;
    }

    /// <summary>Registers the default dialog window (no name) or a named one used via <c>ShowDialog(…, windowName)</c>.</summary>
    public static IContainerRegistry RegisterDialogWindow<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TWindow>(this IContainerRegistry registry, string? name = null)
        where TWindow : class, IDialogWindow
        => string.IsNullOrEmpty(name)
            ? registry.Register<IDialogWindow, TWindow>()
            : registry.Register<IDialogWindow, TWindow>(name!);

    /// <summary>Registers a navigation target whose view model is supplied by the view itself.</summary>
    public static IContainerRegistry RegisterForNavigation<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView>(this IContainerRegistry registry, string? name = null)
    {
        registry.Register<TView>();
        GetViews(registry).Add(new ViewRegistration(ViewKind.Navigation, NameOf<TView>(name), typeof(TView), c => c.Resolve<TView>()!));
        return registry;
    }

    /// <summary>Registers a navigation target and its view model.</summary>
    public static IContainerRegistry RegisterForNavigation<[DynamicallyAccessedMembers(TypeAccess.Constructors)] TView, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TViewModel>(this IContainerRegistry registry, string? name = null)
    {
        registry.Register<TView>();
        if (!registry.IsRegistered(typeof(TViewModel))) registry.Register<TViewModel>();
        ViewModelLocationProvider.Register<TView, TViewModel>();
        GetViews(registry).Add(new ViewRegistration(ViewKind.Navigation, NameOf<TView>(name), typeof(TView), c => c.Resolve<TView>()!,
            typeof(TViewModel), c => c.Resolve<TViewModel>()!));
        return registry;
    }

    private static string NameOf<TView>(string? name) => string.IsNullOrEmpty(name) ? typeof(TView).Name : name!;

    private static ViewRegistry GetViews(IContainerRegistry registry) =>
        (registry as IViewRegistryProvider)?.Views
        ?? throw new NotSupportedException($"{registry.GetType().Name} does not implement IViewRegistryProvider; use ServiceCollectionContainerExtension.");
}
