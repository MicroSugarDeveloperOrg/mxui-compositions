using MicroSugar.Mxui.Composition;
using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

// Exercises the composition layer in a NativeAOT binary: bootstrapper, DI (incl. unregistered concrete
// types and constructor injection), modules, events, overlay + native-window (fallback) dialogs, navigation.
var failures = new List<string>();
void Check(bool condition, string what)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {what}");
    if (!condition) failures.Add(what);
}

try
{
    var shell = new SmokeShell();
    var bootstrapper = new SmokeBootstrapper(shell);
    bootstrapper.Run();
    var container = bootstrapper.Container;

    Check(SmokeModule.Initialized, "module RegisterTypes + OnInitialized");
    Check(container.Resolve<Consumer>().Clock is SystemClock, "unregistered concrete type with constructor injection");
    Check(ReferenceEquals(container.Resolve<IClock>(), container.Resolve<IClock>()), "singleton");

    var received = new List<int>();
    container.Resolve<IEventAggregator>().GetEvent<NumberEvent>().Subscribe(received.Add, ThreadOption.PublisherThread, true, n => n > 0);
    container.Resolve<IEventAggregator>().GetEvent<NumberEvent>().Publish(0);
    container.Resolve<IEventAggregator>().GetEvent<NumberEvent>().Publish(5);
    Check(received.SequenceEqual(new[] { 5 }), "event with filter");

    var dialogs = container.Resolve<IDialogService>();
    foreach (var windowName in new[] { DialogWindowNames.Overlay, DialogWindowNames.Native })
    {
        IDialogResult? result = null;
        dialogs.ShowDialog("Ask", new DialogParameters("?question=Continue"), r => result = r, windowName);
        shell.Settle();
        var vm = AskViewModel.Last!;
        Check(vm.Question == "Continue" && result is null, $"{windowName}: opened with parameters");
        vm.Close(ButtonResult.Yes);
        shell.Settle();
        Check(result?.Result == ButtonResult.Yes, $"{windowName}: result after RequestClose");
    }

    var regions = container.Resolve<IRegionManager>();
    NavigationResult? navigation = null;
    regions.RequestNavigate("Main", "Page?id=7", r => navigation = r);
    var page = shell.Region.Content as PageView;
    Check(navigation?.Result == true && page?.DataContext is PageViewModel { Id: 7 }, "navigation with query parameter and view model");
    regions.RequestNavigate("Main", "Page?id=7");
    Check(ReferenceEquals(page, shell.Region.Content), "navigation reuses the view");

    var autoWired = new PageView();
    ViewModelLocator.SetAutoWireViewModel(autoWired, true);
    Check(autoWired.DataContext is PageViewModel, "AutoWireViewModel");
}
catch (Exception error)
{
    Console.WriteLine($"FAIL exception: {error}");
    failures.Add("exception");
}

Console.WriteLine(failures.Count == 0 ? "AOT SMOKE OK" : $"AOT SMOKE FAILED ({failures.Count})");
return failures.Count == 0 ? 0 : 1;

public interface IClock { DateTime Now { get; } }
public sealed class SystemClock : IClock { public DateTime Now => DateTime.UtcNow; }
public sealed class Consumer(IClock clock) { public IClock Clock { get; } = clock; }
public sealed class NumberEvent : PubSubEvent<int> { }

public sealed class SmokeModule : IModule
{
    public static bool Initialized { get; private set; }
    public void RegisterTypes(IContainerRegistry containerRegistry) => containerRegistry.RegisterSingleton<IClock, SystemClock>();
    public void OnInitialized(IContainerProvider containerProvider) => Initialized = containerProvider.Resolve<IClock>() is SystemClock;
}

public sealed class AskView : DrawingStack
{
    public AskView() => Children.Add(new DrawingTextBlock { Text = "Continue?" });
}

public sealed class AskViewModel : BindableBase, IDialogAware
{
    public static AskViewModel? Last { get; private set; }
    public AskViewModel(IClock clock) { _ = clock; Last = this; }
    public string? Question { get; private set; }
    public string Title => "Ask";
    public event Action<IDialogResult>? RequestClose;
    public bool CanCloseDialog() => true;
    public void OnDialogClosed() { }
    public void OnDialogOpened(IDialogParameters parameters) => Question = parameters.GetValue<string>("question");
    public void Close(ButtonResult result) => RequestClose?.Invoke(new DialogResult(result));
}

public sealed class PageView : DrawingStack { }

public sealed class PageViewModel : INavigationAware
{
    public int Id { get; private set; }
    public void OnNavigatedTo(NavigationContext navigationContext) => Id = navigationContext.Parameters.GetValue<int>("id");
    public bool IsNavigationTarget(NavigationContext navigationContext) => navigationContext.Parameters.GetValue<int>("id") == Id;
    public void OnNavigatedFrom(NavigationContext navigationContext) { }
}

public sealed class SmokeShell
{
    private readonly IDisposable _styles;

    public SmokeShell()
    {
        Region = new DrawingContentControl { Width = 600, Height = 400 };
        RegionManager.SetRegionName(Region, "Main");
        Root = new DrawingCanvas();
        Root.Children.Add(Region);
        Scene = new DrawingScene(null) { Content = Root, AnimationsEnabled = false };
        _styles = AntDesignStyles.Attach(Scene);
        Scene.OnLoaded();
        Scene.OnGotFocus(EventArgs.Empty);
        Settle();
    }

    public DrawingScene Scene { get; }
    public DrawingCanvas Root { get; }
    public DrawingContentControl Region { get; }

    public void Settle()
    {
        Scene.Animations.Tick(TimeSpan.FromSeconds(1));
        Scene.Measure(1024, 768);
        Scene.Arrange(new(0, 0, 1024, 768));
        Scene.UpdateLayout();
    }
}

public sealed class SmokeBootstrapper(SmokeShell shell) : MxuiCompositionBootstrapper
{
    protected override void ConfigureDialogs(MxuiDialogOptions options)
    {
        options.OverlayTarget = () => shell.Root;
        options.IsMultiWindowSupported = () => false; // no native windows in a console process: Native falls back to the overlay
    }

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterDialog<AskView, AskViewModel>("Ask");
        containerRegistry.RegisterForNavigation<PageView, PageViewModel>("Page");
    }

    protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog) => moduleCatalog.AddModule<SmokeModule>();

    protected override object? CreateShell() => shell;
}
