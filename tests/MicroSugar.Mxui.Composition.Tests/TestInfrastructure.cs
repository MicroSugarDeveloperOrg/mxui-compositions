using System.ComponentModel;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;

[assembly: DoNotParallelize]

namespace MicroSugar.Mxui.Composition.Tests;

/// <summary>A UI-free "view": holds a data context like a control would.</summary>
public class FakeView : IDataContextHost
{
    public object? DataContext { get; set; }
}

/// <summary>A UI-free single-content container used as a region target.</summary>
public sealed class FakeContentHost
{
    public object? Content { get; set; }
}

public sealed class FakeContentRegionAdapter : ContentRegionAdapterBase<FakeContentHost>
{
    protected override void SetContent(FakeContentHost regionTarget, object? content) => regionTarget.Content = content;
}

/// <summary>Dialog window double: records how it was shown; Close runs Closing/Closed like a real window.</summary>
public class FakeDialogWindow : IDialogWindow
{
    public static readonly List<FakeDialogWindow> Created = new();

    public FakeDialogWindow() => Created.Add(this);

    public object? Content { get; set; }
    public object? DataContext { get; set; }
    public string? Title { get; set; }
    public IDialogResult? Result { get; set; }
    public bool IsOpen { get; private set; }
    public bool WasModal { get; private set; }
    public int CloseAttempts { get; private set; }

    public event EventHandler<CancelEventArgs>? Closing;
    public event EventHandler? Closed;

    public void Show() { IsOpen = true; WasModal = false; }
    public void ShowDialog() { IsOpen = true; WasModal = true; }

    public void Close()
    {
        CloseAttempts++;
        var args = new CancelEventArgs();
        Closing?.Invoke(this, args);
        if (args.Cancel) return;
        IsOpen = false;
        Closed?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class OtherFakeDialogWindow : FakeDialogWindow { }

/// <summary>Bootstrapper for tests: fake binder-compatible views, fake dialog window, fake region adapter.</summary>
public class TestBootstrapper : CompositionBootstrapper
{
    public Action<IContainerRegistry>? Register { get; init; }
    public Action<IModuleCatalog>? Modules { get; init; }
    public Func<IContainerProvider, object?>? ShellFactory { get; init; }
    public List<string> Steps { get; } = new();

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        Steps.Add("RegisterTypes");
        containerRegistry.RegisterDialogWindow<FakeDialogWindow>();
        containerRegistry.RegisterDialogWindow<OtherFakeDialogWindow>("Other");
        Register?.Invoke(containerRegistry);
    }

    protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog)
    {
        Steps.Add("ConfigureModuleCatalog");
        Modules?.Invoke(moduleCatalog);
    }

    protected override void ConfigureRegionAdapterMappings(RegionAdapterMappings regionAdapterMappings)
    {
        Steps.Add("ConfigureRegionAdapterMappings");
        regionAdapterMappings.RegisterMapping<FakeContentHost>(new FakeContentRegionAdapter());
    }

    protected override object? CreateShell()
    {
        Steps.Add("CreateShell");
        return ShellFactory?.Invoke(Container);
    }

    protected override void InitializeShell(object shell) => Steps.Add("InitializeShell");

    protected override void InitializeModules()
    {
        Steps.Add("InitializeModules");
        base.InitializeModules();
    }

    protected override void OnInitialized() => Steps.Add("OnInitialized");

    public static TestBootstrapper Start(Action<IContainerRegistry>? register = null, Action<IModuleCatalog>? modules = null, Func<IContainerProvider, object?>? shell = null)
    {
        var bootstrapper = new TestBootstrapper { Register = register, Modules = modules, ShellFactory = shell };
        bootstrapper.Run();
        return bootstrapper;
    }
}

public abstract class CompositionTestBase
{
    [TestInitialize]
    public void ResetGlobals()
    {
        ContainerLocator.ResetContainer();
        ViewModelLocationProvider.Reset();
        RegionManager.ResetDeclaredRegions();
        FakeDialogWindow.Created.Clear();
    }
}
