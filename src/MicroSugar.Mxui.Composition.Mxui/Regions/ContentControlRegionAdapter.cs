using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Composition.Regions;

/// <summary>
/// Region on a <see cref="DrawingContentControl"/> (Prism 8: <c>ContentControlRegionAdapter</c>): one active
/// view shown as <see cref="DrawingContentControl.Content"/>. Inactive views are detached, not disposed, so
/// navigation can reuse them.
/// </summary>
public sealed class ContentControlRegionAdapter : ContentRegionAdapterBase<DrawingContentControl>
{
    protected override void SetContent(DrawingContentControl regionTarget, object? content) => regionTarget.Content = content;
}

/// <summary>
/// Region declaration as an mxui attached property (Prism 8: <c>RegionManager.RegionName</c> in XAML).
/// In C# the same is <c>RegionManager.SetRegionName(control, "MainRegion")</c>.
/// </summary>
public static class RegionManagerProperties
{
    public static readonly BindableProperty<DrawingElement, string?> RegionNameProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(RegionManagerProperties), "RegionName", null,
            propertyChanged: static (element, _, name) => { if (!string.IsNullOrEmpty(name)) RegionManager.SetRegionName(element, name!); });

    public static string? GetRegionName(DrawingElement element) => element.GetValue(RegionNameProperty);

    public static void SetRegionName(DrawingElement element, string? regionName) => element.SetValue(RegionNameProperty, regionName);
}
