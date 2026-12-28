using MicroSugar.Mxui.Composition.Common;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>Prism 8: <c>Prism.Regions.INavigationParameters</c>.</summary>
public interface INavigationParameters : IParameters { }

/// <summary>Prism 8: <c>Prism.Regions.NavigationParameters</c>.</summary>
public class NavigationParameters : ParametersBase, INavigationParameters
{
    public NavigationParameters() { }
    public NavigationParameters(string? query) : base(query) { }
}

/// <summary>Prism 8: <c>Prism.Regions.NavigationContext</c>.</summary>
public class NavigationContext
{
    public NavigationContext(IRegionNavigationService? navigationService, Uri uri) : this(navigationService, uri, null) { }

    /// <summary>Parameters are the query of <paramref name="uri"/> followed by <paramref name="navigationParameters"/>.</summary>
    public NavigationContext(IRegionNavigationService? navigationService, Uri uri, INavigationParameters? navigationParameters)
    {
        NavigationService = navigationService;
        Uri = uri ?? throw new ArgumentNullException(nameof(uri));
        var (_, query) = UriParsing.Split(uri);
        var parameters = new NavigationParameters(query);
        if (navigationParameters is not null)
            foreach (var entry in navigationParameters) parameters.Add(entry.Key, entry.Value);
        Parameters = parameters;
    }

    public IRegionNavigationService? NavigationService { get; }
    public Uri Uri { get; }
    public NavigationParameters Parameters { get; }
}

/// <summary>Prism 8: <c>Prism.Regions.NavigationResult</c>.</summary>
public class NavigationResult
{
    public NavigationResult(NavigationContext context, bool? result)
    {
        Context = context;
        Result = result;
    }

    public NavigationResult(NavigationContext context, Exception error)
    {
        Context = context;
        Error = error;
        Result = false;
    }

    public bool? Result { get; }
    public Exception? Error { get; }
    public NavigationContext Context { get; }
}

/// <summary>Implemented by views / view models taking part in navigation (Prism 8: <c>INavigationAware</c>).</summary>
public interface INavigationAware
{
    void OnNavigatedTo(NavigationContext navigationContext);
    /// <summary>True to reuse this existing instance for the navigation request.</summary>
    bool IsNavigationTarget(NavigationContext navigationContext);
    void OnNavigatedFrom(NavigationContext navigationContext);
}

/// <summary>Confirms leaving an active view or view model, using the Prism 8 callback shape.</summary>
public interface IConfirmNavigationRequest : INavigationAware
{
    /// <summary>Completes this confirmation with true to proceed or false to cancel.</summary>
    void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback);
}

/// <summary>
/// When <see cref="KeepAlive"/> is false the view is removed from the region once it is deactivated
/// by navigation (Prism 8: <c>IRegionMemberLifetime</c>).
/// </summary>
public interface IRegionMemberLifetime
{
    bool KeepAlive { get; }
}

/// <summary>Navigation inside one region (Prism 8: <c>IRegionNavigationService</c>, without the journal).</summary>
public interface IRegionNavigationService
{
    IRegion? Region { get; set; }
    event EventHandler<RegionNavigationEventArgs>? Navigating;
    event EventHandler<RegionNavigationEventArgs>? Navigated;
    event EventHandler<RegionNavigationFailedEventArgs>? NavigationFailed;
    void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback, INavigationParameters? navigationParameters);
}

public class RegionNavigationEventArgs : EventArgs
{
    public RegionNavigationEventArgs(NavigationContext navigationContext) => NavigationContext = navigationContext;
    public NavigationContext NavigationContext { get; }
    public Uri Uri => NavigationContext.Uri;
}

public class RegionNavigationFailedEventArgs : EventArgs
{
    public RegionNavigationFailedEventArgs(NavigationContext navigationContext, Exception? error)
    {
        NavigationContext = navigationContext;
        Error = error;
    }
    public NavigationContext NavigationContext { get; }
    public Exception? Error { get; }
}

internal static class UriParsing
{
    /// <summary>Splits a navigation URI into the target name (no leading '/') and its query string.</summary>
    public static (string Target, string? Query) Split(Uri uri)
    {
        var text = uri.IsAbsoluteUri ? uri.AbsolutePath + uri.Query : uri.OriginalString;
        var mark = text.IndexOf('?');
        var path = mark < 0 ? text : text.Substring(0, mark);
        var query = mark < 0 ? null : text.Substring(mark);
        return (Uri.UnescapeDataString(path).TrimStart('/'), query);
    }

    public static Uri Parse(string target)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        return new Uri(target, UriKind.RelativeOrAbsolute);
    }
}
