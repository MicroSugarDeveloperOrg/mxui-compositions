using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace MicroSugar.Mxui.Composition.Tests;

public sealed class ConfirmView : FakeView { }

public sealed class ConfirmViewModel : BindableBase, IDialogAware
{
    private string _title = "Confirm";
    public static ConfirmViewModel? Last { get; private set; }

    public ConfirmViewModel(IClock clock)
    {
        Clock = clock;
        Last = this;
    }

    public IClock Clock { get; }
    public IDialogParameters? OpenedWith { get; private set; }
    public bool Closed { get; private set; }
    public bool AllowClose { get; set; } = true;

    public string Title { get => _title; set => SetProperty(ref _title, value); }

    public event Action<IDialogResult>? RequestClose;

    public bool CanCloseDialog() => AllowClose;
    public void OnDialogClosed() => Closed = true;
    public void OnDialogOpened(IDialogParameters parameters)
    {
        OpenedWith = parameters;
        Title = parameters.GetValue<string>("Title") ?? Title;
    }

    public void Close(ButtonResult result, IDialogParameters? parameters = null) =>
        RequestClose?.Invoke(new DialogResult(result, parameters ?? new DialogParameters()));
}

/// <summary>A dialog whose view model comes from the view itself.</summary>
public sealed class SelfContainedView : FakeView, IDialogAware
{
    public SelfContainedView() => DataContext = this;
    public string Title => "Self";
    public event Action<IDialogResult>? RequestClose;
    public bool CanCloseDialog() => true;
    public void OnDialogClosed() { }
    public void OnDialogOpened(IDialogParameters parameters) => RequestClose?.Invoke(new DialogResult(ButtonResult.Yes));
}

public sealed class NotADialogView : FakeView { }

[TestClass]
public sealed class DialogTests : CompositionTestBase
{
    private static IDialogService Start(Action<IContainerRegistry>? more = null) =>
        TestBootstrapper.Start(r =>
        {
            r.RegisterSingleton<IClock, FixedClock>();
            r.RegisterDialog<ConfirmView, ConfirmViewModel>("Confirm");
            r.RegisterDialog<ConfirmView, ConfirmViewModel>("ConfirmOther", "Other");
            r.RegisterDialog<SelfContainedView>();
            r.RegisterDialog<NotADialogView>();
            more?.Invoke(r);
        }).Container.Resolve<IDialogService>();

    private static FakeDialogWindow Window => FakeDialogWindow.Created.Last();

    [TestMethod]
    public void ShowDialogWiresViewModelAndPassesParameters()
    {
        var service = Start();
        service.ShowDialog("Confirm", new DialogParameters { { "Title", "Delete method?" }, { "Id", 7 } }, null);

        var vm = ConfirmViewModel.Last!;
        Assert.IsTrue(Window.IsOpen);
        Assert.IsTrue(Window.WasModal);
        Assert.IsInstanceOfType<ConfirmView>(Window.Content);
        Assert.AreSame(vm, ((ConfirmView)Window.Content!).DataContext);
        Assert.AreSame(vm, Window.DataContext);
        Assert.AreEqual(7, vm.OpenedWith!.GetValue<int>("Id"));
        Assert.AreEqual("Delete method?", Window.Title);
        Assert.IsInstanceOfType<FixedClock>(vm.Clock, "view models get constructor injection");
    }

    [TestMethod]
    public void RequestCloseDeliversResultAndCleansUp()
    {
        var service = Start();
        IDialogResult? result = null;
        service.ShowDialog("Confirm", null, r => result = r);
        var window = Window;
        var vm = ConfirmViewModel.Last!;

        vm.Close(ButtonResult.OK, new DialogParameters { { "Answer", "yes" } });

        Assert.IsNotNull(result);
        Assert.AreEqual(ButtonResult.OK, result.Result);
        Assert.AreEqual("yes", result.Parameters.GetValue<string>("Answer"));
        Assert.IsFalse(window.IsOpen);
        Assert.IsTrue(vm.Closed);
        Assert.IsNull(window.Content);
        Assert.IsNull(window.DataContext);
    }

    [TestMethod]
    public void CanCloseDialogFalseKeepsTheDialogOpen()
    {
        var service = Start();
        IDialogResult? result = null;
        service.ShowDialog("Confirm", null, r => result = r);
        var vm = ConfirmViewModel.Last!;
        vm.AllowClose = false;

        vm.Close(ButtonResult.OK);
        Window.Close(); // e.g. Esc / title-bar close

        Assert.IsTrue(Window.IsOpen);
        Assert.IsNull(result);
        Assert.IsFalse(vm.Closed);

        vm.AllowClose = true;
        vm.Close(ButtonResult.Cancel);
        Assert.AreEqual(ButtonResult.Cancel, result!.Result);
    }

    [TestMethod]
    public void ClosingWithoutResultReportsNone()
    {
        var service = Start();
        IDialogResult? result = null;
        service.ShowDialog("Confirm", null, r => result = r);
        Window.Close();
        Assert.AreEqual(ButtonResult.None, result!.Result);
        Assert.AreEqual(0, result.Parameters.Count);
    }

    [TestMethod]
    public void TitleFollowsTheViewModel()
    {
        var service = Start();
        service.ShowDialog("Confirm", null, null);
        ConfirmViewModel.Last!.Title = "Changed";
        Assert.AreEqual("Changed", Window.Title);
    }

    [TestMethod]
    public void ShowIsNonModal()
    {
        var service = Start();
        service.Show("Confirm", null, null);
        Assert.IsTrue(Window.IsOpen);
        Assert.IsFalse(Window.WasModal);
    }

    [TestMethod]
    public void WindowNameChoosesTheHost()
    {
        var service = Start();
        service.ShowDialog("Confirm", null, null, "Other");
        Assert.IsInstanceOfType<OtherFakeDialogWindow>(Window, "explicit window name");

        service.ShowDialog("ConfirmOther", null, null);
        Assert.IsInstanceOfType<OtherFakeDialogWindow>(Window, "window name given at registration");

        service.ShowDialog("Confirm", null, null);
        Assert.IsNotInstanceOfType<OtherFakeDialogWindow>(Window, "default window");
    }

    [TestMethod]
    public void ViewImplementingIDialogAwareWorksWithoutViewModel()
    {
        var service = Start();
        IDialogResult? result = null;
        service.ShowDialog(nameof(SelfContainedView), null, r => result = r);
        Assert.AreEqual(ButtonResult.Yes, result!.Result);
    }

    [TestMethod]
    public void ErrorsForUnknownDialogMissingDialogAwareAndUnknownWindow()
    {
        var service = Start();
        Assert.ThrowsExactly<DialogException>(() => service.ShowDialog("Nope", null, null));
        Assert.ThrowsExactly<DialogException>(() => service.ShowDialog(nameof(NotADialogView), null, null));
        Assert.ThrowsExactly<DialogException>(() => service.ShowDialog("Confirm", null, null, "NoSuchWindow"));
    }

    [TestMethod]
    public async Task ShowDialogAsyncCompletesWhenTheDialogCloses()
    {
        var service = Start();
        var pending = service.ShowDialogAsync("Confirm", new DialogParameters { { "Title", "Async" } });
        Assert.IsFalse(pending.IsCompleted);

        ConfirmViewModel.Last!.Close(ButtonResult.Yes);
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(ButtonResult.Yes, result.Result);
    }

    [TestMethod]
    public async Task ShowDialogAsyncFaultsForUnknownDialog()
    {
        var service = Start();
        await Assert.ThrowsExactlyAsync<DialogException>(() => service.ShowDialogAsync("Nope"));
    }

    [TestMethod]
    public void RegisterDialogAddsViewModelLocatorMapping()
    {
        Start();
        Assert.IsTrue(ViewModelLocationProvider.IsRegistered(typeof(ConfirmView)));
        var view = new ConfirmView();
        ViewModelLocationProvider.AutoWireViewModelChanged(view, (v, vm) => ((FakeView)v).DataContext = vm);
        Assert.IsInstanceOfType<ConfirmViewModel>(view.DataContext);
    }
}
