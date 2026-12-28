using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Composition.Mvvm;

/// <summary>
/// <c>AutoWireViewModel</c> for mxui elements (Prism 8: <c>Prism.Mvvm.ViewModelLocator</c>). Setting it to
/// true creates the view model mapped in <see cref="ViewModelLocationProvider"/> and sets it as the
/// element's <see cref="DrawingElement.DataContext"/>. Mappings are explicit (no naming convention).
/// </summary>
public static class ViewModelLocator
{
    public static readonly BindableProperty<DrawingElement, bool?> AutoWireViewModelProperty =
        BindableProperty<DrawingElement, bool?>.CreateAttached(typeof(ViewModelLocator), "AutoWireViewModel", null,
            propertyChanged: static (element, _, value) =>
            {
                if (value == true) ViewModelLocationProvider.AutoWireViewModelChanged(element, static (view, vm) => ((DrawingElement)view).DataContext = vm);
            });

    public static bool? GetAutoWireViewModel(DrawingElement element) => element.GetValue(AutoWireViewModelProperty);

    public static void SetAutoWireViewModel(DrawingElement element, bool? value) => element.SetValue(AutoWireViewModelProperty, value);
}
