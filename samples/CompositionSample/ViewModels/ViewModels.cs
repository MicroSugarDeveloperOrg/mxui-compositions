using CompositionSample.Events;
using MicroSugar.Mxui.Composition.Commands;
using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace CompositionSample.ViewModels;

/// <summary>Region names used by the shell.</summary>
public static class RegionNames
{
    public const string Main = "MainRegion";
    public const string Status = "StatusRegion";
}

public interface IGreetingService
{
    string Greet(string name);
}

public sealed class GreetingService : IGreetingService
{
    public string Greet(string name) => $"Hello, {name} — from the container ({PlatformName.Value}).";
}

/// <summary>Shell commands: navigation and the two dialog presentations.</summary>
public sealed class ShellViewModel : BindableBase
{
    private readonly IRegionManager _regionManager;
    private readonly IDialogService _dialogService;
    private readonly IEventAggregator _events;

    public ShellViewModel(IRegionManager regionManager, IDialogService dialogService, IEventAggregator events)
    {
        _regionManager = regionManager;
        _dialogService = dialogService;
        _events = events;
        GoHomeCommand = new DelegateCommand(() => Navigate("Home"));
        GoSettingsCommand = new DelegateCommand(() => Navigate("Settings?section=general"));
        OverlayDialogCommand = new DelegateCommand(() => Confirm(DialogWindowNames.Overlay));
        NativeDialogCommand = new DelegateCommand(() => Confirm(DialogWindowNames.Native));
        AwaitDialogCommand = new DelegateCommand(async () =>
        {
            var result = await _dialogService.ShowDialogAsync("Confirm", new DialogParameters { { "Message", "Awaited with ShowDialogAsync." } });
            Publish($"await ShowDialogAsync → {result.Result}");
        });
    }

    public DelegateCommand GoHomeCommand { get; }
    public DelegateCommand GoSettingsCommand { get; }
    public DelegateCommand OverlayDialogCommand { get; }
    public DelegateCommand NativeDialogCommand { get; }
    public DelegateCommand AwaitDialogCommand { get; }

    private void Navigate(string target) =>
        _regionManager.RequestNavigate(RegionNames.Main, target, r => Publish(r.Result == true ? $"Navigated to {target}" : $"Navigation failed: {r.Error?.Message}"));

    private void Confirm(string windowName)
    {
        var parameters = new DialogParameters { { "Title", $"{windowName} dialog" }, { "Message", $"Shown with windowName = \"{windowName}\"." } };
        var order = new List<string>();
        _dialogService.ShowDialog("Confirm", parameters, r => { order.Add("callback"); Publish($"{windowName}: {r.Result} {r.Parameters.GetValue<string>("Note")}"); }, windowName);
        order.Add("ShowDialog returned");
        // WinForms native window: "callback" comes first (blocking modal loop); overlay: "ShowDialog returned" first.
        Publish($"{windowName}: {string.Join(" → ", order)}");
    }

    private void Publish(string message) => _events.GetEvent<StatusEvent>().Publish(message);
}

public sealed class HomeViewModel : BindableBase, INavigationAware
{
    private readonly IGreetingService _greetings;
    private string _greeting = string.Empty;
    private int _visits;

    public HomeViewModel(IGreetingService greetings) => _greetings = greetings;

    public string Greeting { get => _greeting; private set => SetProperty(ref _greeting, value); }

    public void OnNavigatedTo(NavigationContext navigationContext)
    {
        _visits++;
        Greeting = _greetings.Greet("mxui") + $" Visit #{_visits} (same view instance is reused).";
    }

    public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    public void OnNavigatedFrom(NavigationContext navigationContext) { }
}

public sealed class SettingsViewModel : BindableBase, INavigationAware
{
    private string _section = string.Empty;

    public string Section { get => _section; private set => SetProperty(ref _section, value); }

    public void OnNavigatedTo(NavigationContext navigationContext) =>
        Section = $"Settings — section \"{navigationContext.Parameters.GetValue<string>("section")}\" (from the navigation URI query).";

    public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    public void OnNavigatedFrom(NavigationContext navigationContext) { }
}

/// <summary>A Prism-style dialog view model: identical code would compile against Prism 8 with other usings.</summary>
public sealed class ConfirmDialogViewModel : BindableBase, IDialogAware
{
    private string _title = "Confirm";
    private string _message = string.Empty;
    private string _note = string.Empty;

    // Self-test hooks (SelfTest.cs).
    internal static ConfirmDialogViewModel? LastOpened { get; private set; }
    internal static int OpenCount { get; private set; }
    internal static bool RefuseClose { get; set; }

    public ConfirmDialogViewModel()
    {
        OkCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.OK, new DialogParameters { { "Note", Note } })));
        CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
    }

    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public string Note { get => _note; set => SetProperty(ref _note, value); }
    public DelegateCommand OkCommand { get; }
    public DelegateCommand CancelCommand { get; }

    public event Action<IDialogResult>? RequestClose;

    public bool CanCloseDialog() => !RefuseClose;
    public void OnDialogClosed() { }

    public void OnDialogOpened(IDialogParameters parameters)
    {
        LastOpened = this;
        OpenCount++;
        Title = parameters.GetValue<string>("Title") ?? Title;
        Message = parameters.GetValue<string>("Message") ?? string.Empty;
    }
}

public sealed class StatusBarViewModel : BindableBase
{
    private string _status = "Ready.";

    public StatusBarViewModel(IEventAggregator events) =>
        events.GetEvent<StatusEvent>().Subscribe(message => Status = message, ThreadOption.UIThread, keepSubscriberReferenceAlive: true);

    public string Status { get => _status; private set => SetProperty(ref _status, value); }
}
