using CompositionSample.ViewModels;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.CSharpMarkup;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using static MicroSugar.Mxui.CSharpMarkup.UI;

namespace CompositionSample.Views;

/// <summary>
/// A view that builds its content once its view model arrives as the DataContext — the composition
/// layer sets it (RegisterForNavigation / RegisterDialog pair view and view model explicitly).
/// </summary>
public abstract class ViewBase<TViewModel> : DrawingUserControl where TViewModel : class
{
    private bool _built;

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (_built || property != DataContextProperty || newValue is not TViewModel viewModel) return;
        _built = true;
        Children.Add(Build(viewModel));
    }

    protected abstract IDrawingElement Build(TViewModel viewModel);

    protected static DrawingTextBlock Bound<TSource>(TSource source, Func<TSource, string> read, string property) where TSource : class
        => Text().Bind(DrawingTextBlock.TextProperty, TypedBinding.Create(source, read, property));
}

/// <summary>The main window: a toolbar, the main region and the status region.</summary>
public sealed class ShellWindow : Window
{
    public ShellViewModel ViewModel { get; }

    public ShellWindow(IMxuiApplication application, IContainerProvider container)
    {
        Title = "Mxui.Composition sample";
        Width = 960;
        Height = 640;
        ViewModel = container.Resolve<ShellViewModel>();
        var shell = new ShellView { DataContext = ViewModel };
        var scene = new DrawingScene(application) { Content = shell };
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        Content = new DrawingContentView(scene);
    }
}

public sealed class ShellView : ViewBase<ShellViewModel>
{
    protected override IDrawingElement Build(ShellViewModel vm)
    {
        var main = new DrawingContentControl();
        var status = new DrawingContentControl();
        // Prism: prism:RegionManager.RegionName="MainRegion"
        RegionManager.SetRegionName(main, RegionNames.Main);
        RegionManager.SetRegionName(status, RegionNames.Status);

        var toolbar = HStack(
            Button("Home").Command(vm.GoHomeCommand),
            Button("Settings").Command(vm.GoSettingsCommand),
            Button("Overlay dialog").Command(vm.OverlayDialogCommand).Classes("primary"),
            Button("Native window dialog").Command(vm.NativeDialogCommand).Classes("primary"),
            Button("await ShowDialogAsync").Command(vm.AwaitDialogCommand)
        ).Spacing(8);
        main.Margin = new Thickness(0, 16, 0, 16);
        main.MinHeight = 360;
        return VStack(toolbar, main, Text("Status (contributed by StatusModule):").FontSize(12), status).Margin(16);
    }
}

public sealed class HomeView : ViewBase<HomeViewModel>
{
    protected override IDrawingElement Build(HomeViewModel vm) => VStack(
        Text("Home").FontSize(24),
        Bound(vm, static v => v.Greeting, nameof(vm.Greeting))
    ).Spacing(8);
}

public sealed class SettingsView : ViewBase<SettingsViewModel>
{
    protected override IDrawingElement Build(SettingsViewModel vm) => VStack(
        Text("Settings").FontSize(24),
        Bound(vm, static v => v.Section, nameof(vm.Section))
    ).Spacing(8);
}

public sealed class ConfirmDialogView : ViewBase<ConfirmDialogViewModel>
{
    protected override IDrawingElement Build(ConfirmDialogViewModel vm)
    {
        var note = Input().Bind(DrawingTextBox.TextProperty,
            TypedBinding.Create(vm, static v => v.Note, nameof(vm.Note), static (v, value) => v.Note = value ?? string.Empty));
        return VStack(
            Bound(vm, static v => v.Message, nameof(vm.Message)),
            Text("Note (returned in the dialog result):"),
            note,
            HStack(
                Button("Cancel").Command(vm.CancelCommand),
                Button("OK").Command(vm.OkCommand).Classes("primary")
            ).Spacing(8)
        ).Spacing(12);
    }
}

public sealed class StatusBarView : ViewBase<StatusBarViewModel>
{
    protected override IDrawingElement Build(StatusBarViewModel vm) => Bound(vm, static v => v.Status, nameof(vm.Status));
}
