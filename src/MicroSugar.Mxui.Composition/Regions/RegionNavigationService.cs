using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>
/// Prism 8 navigation sequence for one region: confirm leaving with <see cref="IConfirmNavigationRequest"/>,
/// then <see cref="INavigationAware.OnNavigatedFrom"/> on the
/// active views → find an existing view of the target type whose <see cref="INavigationAware.IsNavigationTarget"/>
/// accepts the request (views without <see cref="INavigationAware"/> always accept), else create and add one →
/// activate → <see cref="INavigationAware.OnNavigatedTo"/> → callback. Deactivated views whose
/// <see cref="IRegionMemberLifetime.KeepAlive"/> is false are removed.
/// While leave confirmation is pending, additional requests for the same region are cancelled.
/// </summary>
public class RegionNavigationService : IRegionNavigationService
{
    private readonly IContainerProvider _container;
    private readonly ViewRegistry _views;
    private readonly IViewModelBinder _binder;
    private bool _confirmingNavigation;

    public RegionNavigationService(IContainerProvider container, ViewRegistry views, IViewModelBinder binder)
    {
        _container = container;
        _views = views;
        _binder = binder;
    }

    public IRegion? Region { get; set; }

    public event EventHandler<RegionNavigationEventArgs>? Navigating;
    public event EventHandler<RegionNavigationEventArgs>? Navigated;
    public event EventHandler<RegionNavigationFailedEventArgs>? NavigationFailed;

    public void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters)
    {
        if (navigationCallback is null) throw new ArgumentNullException(nameof(navigationCallback));
        if (target is null) throw new ArgumentNullException(nameof(target));
        var context = new NavigationContext(this, target, navigationParameters);
        if (_confirmingNavigation)
        {
            CancelNavigation(context, navigationCallback);
            return;
        }

        Task<bool> confirmation;
        IRegion region;
        object[] activeViews;
        _confirmingNavigation = true;
        try
        {
            region = Region ?? throw new InvalidOperationException("The navigation service is not attached to a region.");
            activeViews = region.ActiveViews.ToArray();
            confirmation = ConfirmLeavingAsync(region, activeViews, context);
        }
        catch (Exception error)
        {
            _confirmingNavigation = false;
            FailNavigation(context, navigationCallback, error);
            return;
        }

        if (confirmation.IsCompletedSuccessfully)
        {
            _confirmingNavigation = false;
            CompleteNavigation(region, activeViews, context, confirmation.Result, navigationCallback);
        }
        else
        {
            CompleteAfterConfirmationAsync(region, activeViews, context, confirmation, navigationCallback);
        }
    }

    private async void CompleteAfterConfirmationAsync(
        IRegion region, object[] activeViews, NavigationContext context, Task<bool> confirmation, Action<NavigationResult> navigationCallback)
    {
        bool approved;
        try
        {
            approved = await confirmation;
        }
        catch (Exception error)
        {
            _confirmingNavigation = false;
            FailNavigation(context, navigationCallback, error);
            return;
        }

        _confirmingNavigation = false;
        CompleteNavigation(region, activeViews, context, approved, navigationCallback);
    }

    private void CompleteNavigation(
        IRegion region, object[] activeViews, NavigationContext context, bool approved, Action<NavigationResult> navigationCallback)
    {
        if (!approved || !IsOriginalRegionState(region, activeViews))
        {
            CancelNavigation(context, navigationCallback);
            return;
        }

        try
        {
            Navigating?.Invoke(this, new RegionNavigationEventArgs(context));

            foreach (var active in region.ActiveViews.ToArray())
                MvvmHelpers.ViewAndViewModelAction<INavigationAware>(_binder, active, n => n.OnNavigatedFrom(context));

            var view = LoadContent(context);
            region.Activate(view);
            RemoveDeactivatedTransientViews(view);

            MvvmHelpers.ViewAndViewModelAction<INavigationAware>(_binder, view, n => n.OnNavigatedTo(context));
        }
        catch (Exception error)
        {
            FailNavigation(context, navigationCallback, error);
            return;
        }

        navigationCallback(new NavigationResult(context, true));
        Navigated?.Invoke(this, new RegionNavigationEventArgs(context));
    }

    private async Task<bool> ConfirmLeavingAsync(IRegion region, object[] activeViews, NavigationContext context)
    {
        var participants = new List<IConfirmNavigationRequest>();
        foreach (var active in activeViews)
            MvvmHelpers.ViewAndViewModelAction<IConfirmNavigationRequest>(_binder, active, participants.Add);

        foreach (var participant in participants)
        {
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            participant.ConfirmNavigationRequest(context, confirmed => answer.TrySetResult(confirmed));
            if (!await answer.Task || !IsOriginalRegionState(region, activeViews))
                return false;
        }

        return true;
    }

    private bool IsOriginalRegionState(IRegion region, object[] activeViews) =>
        ReferenceEquals(Region, region) && activeViews.SequenceEqual(region.ActiveViews, ReferenceEqualityComparer.Instance);

    private void CancelNavigation(NavigationContext context, Action<NavigationResult> navigationCallback)
    {
        NavigationFailed?.Invoke(this, new RegionNavigationFailedEventArgs(context, null));
        navigationCallback(new NavigationResult(context, false));
    }

    private void FailNavigation(NavigationContext context, Action<NavigationResult> navigationCallback, Exception error)
    {
        NavigationFailed?.Invoke(this, new RegionNavigationFailedEventArgs(context, error));
        navigationCallback(new NavigationResult(context, error));
    }

    /// <summary>Finds a reusable view of the target type in the region, or creates and adds a new one.</summary>
    protected virtual object LoadContent(NavigationContext context)
    {
        var (targetName, _) = UriParsing.Split(context.Uri);
        if (!_views.TryGet(ViewKind.Navigation, targetName, out var registration))
            throw new InvalidOperationException($"No view is registered for navigation with the name '{targetName}'. Register it with RegisterForNavigation<TView, TViewModel>(\"{targetName}\").");

        foreach (var candidate in Region!.Views.Where(v => registration.ViewType.IsInstanceOfType(v)).ToArray())
            if (AcceptsNavigation(candidate, context)) return candidate;

        var view = ViewRegistry.CreateView(registration, _container, _binder);
        Region.Add(view);
        return view;
    }

    private bool AcceptsNavigation(object view, NavigationContext context)
    {
        if (view is INavigationAware viewAware && !viewAware.IsNavigationTarget(context)) return false;
        if (_binder.GetDataContext(view) is INavigationAware modelAware && !ReferenceEquals(modelAware, view) && !modelAware.IsNavigationTarget(context)) return false;
        return true;
    }

    private void RemoveDeactivatedTransientViews(object activeView)
    {
        foreach (var view in Region!.Views.ToArray())
        {
            if (ReferenceEquals(view, activeView) || Region.ActiveViews.Contains(view)) continue;
            var keepAlive = true;
            MvvmHelpers.ViewAndViewModelAction<IRegionMemberLifetime>(_binder, view, l => keepAlive &= l.KeepAlive);
            if (!keepAlive) Region.Remove(view);
        }
    }
}
