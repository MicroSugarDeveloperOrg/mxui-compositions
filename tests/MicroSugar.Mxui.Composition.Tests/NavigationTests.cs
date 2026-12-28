using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Regions;

namespace MicroSugar.Mxui.Composition.Tests;

public sealed class PageA : FakeView { }
public sealed class PageB : FakeView { }
public sealed class Header : FakeView { }

public class PageViewModel : INavigationAware
{
    public static readonly List<string> Log = new();
    private static int _next;

    public int Id { get; } = ++_next;
    public string? Key { get; private set; }
    public NavigationContext? LastTo { get; private set; }
    public bool ReuseOnlyForSameKey { get; set; }

    public void OnNavigatedTo(NavigationContext navigationContext)
    {
        LastTo = navigationContext;
        Key = navigationContext.Parameters.GetValue<string>("key");
        Log.Add($"{GetType().Name}#{Id}.To");
    }

    public bool IsNavigationTarget(NavigationContext navigationContext) =>
        !ReuseOnlyForSameKey || navigationContext.Parameters.GetValue<string>("key") == Key;

    public void OnNavigatedFrom(NavigationContext navigationContext) => Log.Add($"{GetType().Name}#{Id}.From");
}

public sealed class PageAViewModel : PageViewModel
{
    public PageAViewModel() => ReuseOnlyForSameKey = true;
}

public sealed class PageBViewModel : PageViewModel, IRegionMemberLifetime
{
    public bool KeepAlive => false;
}

public sealed class ConfirmingPage : FakeView, IConfirmNavigationRequest
{
    internal ClosingConfirmation Confirmation { get; } = new();

    public void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback) =>
        Confirmation.Request(continuationCallback);

    public void OnNavigatedTo(NavigationContext navigationContext) { }
    public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    public void OnNavigatedFrom(NavigationContext navigationContext) => Confirmation.Leaves++;
}

public sealed class ConfirmingViewModel : PageViewModel, IConfirmNavigationRequest
{
    internal ClosingConfirmation Confirmation { get; } = new();

    public void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback) =>
        Confirmation.Request(continuationCallback);
}

internal sealed class ClosingConfirmation
{
    public int Asks { get; private set; }
    public int Leaves { get; set; }
    public bool? Answer { get; set; }
    public Action<bool>? Pending { get; private set; }

    public void Request(Action<bool> continuationCallback)
    {
        Asks++;
        if (Answer is { } answer)
            continuationCallback(answer);
        else
            Pending = continuationCallback;
    }
}

public sealed class Shell
{
    public FakeContentHost Main { get; } = new();
    public FakeContentHost Top { get; } = new();

    public Shell()
    {
        // Declared while the shell is built, as a view would do with RegionManager.RegionName.
        RegionManager.SetRegionName(Main, "Main");
        RegionManager.SetRegionName(Top, "Top");
    }
}

[TestClass]
public sealed class NavigationTests : CompositionTestBase
{
    private TestBootstrapper _bootstrapper = null!;
    private IRegionManager _regions = null!;
    private Shell _shell = null!;

    [TestInitialize]
    public void StartApplication()
    {
        PageViewModel.Log.Clear();
        _bootstrapper = TestBootstrapper.Start(r =>
        {
            r.RegisterForNavigation<PageA, PageAViewModel>();
            r.RegisterForNavigation<PageB, PageBViewModel>("B");
            r.RegisterForNavigation<Header>();
            r.RegisterForNavigation<ConfirmingPage, ConfirmingViewModel>();
        }, shell: _ => new Shell());
        _shell = (Shell)_bootstrapper.Shell!;
        _regions = _bootstrapper.Container.Resolve<IRegionManager>();
    }

    private NavigationResult Navigate(string region, string target, NavigationParameters? parameters = null)
    {
        NavigationResult? result = null;
        _regions.RequestNavigate(region, target, r => result = r, parameters);
        return result!;
    }

    [TestMethod]
    public void RegionsDeclaredByTheShellAreCreated()
    {
        Assert.IsTrue(_regions.Regions.ContainsRegionWithName("Main"));
        Assert.IsTrue(_regions.Regions.ContainsRegionWithName("Top"));
        Assert.AreEqual("Main", RegionManager.GetRegionName(_shell.Main));
        Assert.AreSame(_regions.Regions["Main"], RegionManager.GetRegion(_shell.Main));
    }

    [TestMethod]
    public void NavigateCreatesViewWiresViewModelAndShowsIt()
    {
        var result = Navigate("Main", "PageA?key=one", new NavigationParameters { { "extra", 5 } });

        Assert.IsTrue(result.Result);
        Assert.IsNull(result.Error);
        var view = (PageA)_shell.Main.Content!;
        var vm = (PageAViewModel)view.DataContext!;
        Assert.AreEqual("one", vm.Key);
        Assert.AreEqual(5, vm.LastTo!.Parameters.GetValue<int>("extra"));
        Assert.AreSame(view, _regions.Regions["Main"].ActiveViews.Single());
    }

    [TestMethod]
    public void IsNavigationTargetDecidesReuse()
    {
        Navigate("Main", "PageA?key=one");
        var first = _shell.Main.Content;
        Navigate("Main", "PageA?key=one");
        Assert.AreSame(first, _shell.Main.Content, "same key → reuse");

        Navigate("Main", "PageA?key=two");
        Assert.AreNotSame(first, _shell.Main.Content, "different key → new instance");
        Assert.AreEqual(2, _regions.Regions["Main"].Views.Count());
        Assert.AreEqual(1, _regions.Regions["Main"].ActiveViews.Count());
    }

    [TestMethod]
    public void OnNavigatedFromRunsOnThePreviousView()
    {
        Navigate("Main", "PageA");
        Navigate("Main", "B");
        var a = (PageViewModel)((PageA)_regions.Regions["Main"].Views.First()).DataContext!;
        var b = (PageViewModel)((PageB)_shell.Main.Content!).DataContext!;
        CollectionAssert.AreEqual(new[] { $"PageAViewModel#{a.Id}.To", $"PageAViewModel#{a.Id}.From", $"PageBViewModel#{b.Id}.To" }, PageViewModel.Log);
    }

    [TestMethod]
    public void KeepAliveFalseRemovesTheDeactivatedView()
    {
        Navigate("Main", "B");
        Navigate("Main", "PageA");
        Assert.IsFalse(_regions.Regions["Main"].Views.OfType<PageB>().Any());
    }

    [TestMethod]
    public void MissingRegionAndUnknownTargetFailWithoutThrowing()
    {
        var missingRegion = Navigate("Nope", "PageA");
        Assert.IsFalse(missingRegion.Result);
        Assert.IsNotNull(missingRegion.Error);

        var unknown = Navigate("Main", "NoSuchPage");
        Assert.IsFalse(unknown.Result);
        Assert.IsInstanceOfType<InvalidOperationException>(unknown.Error);
        Assert.IsNull(_shell.Main.Content);
    }

    [TestMethod]
    public void RegisterViewWithRegionPopulatesExistingAndFutureRegions()
    {
        _regions.RegisterViewWithRegion("Top", "Header");
        Assert.IsInstanceOfType<Header>(_shell.Top.Content, "existing region gets the view immediately");

        _regions.RegisterViewWithRegion<PageB>("Later");
        var host = new FakeContentHost();
        RegionManager.SetRegionName(host, "Later");
        Assert.IsInstanceOfType<PageB>(host.Content, "region created later is populated");
        Assert.IsInstanceOfType<PageBViewModel>(((PageB)host.Content!).DataContext, "auto-wired from the navigation registration");
    }

    [TestMethod]
    public async Task RequestNavigateAsyncReturnsTheResult()
    {
        var result = await _regions.RequestNavigateAsync("Main", "PageA");
        Assert.IsTrue(result.Result);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void NavigationRequiresAgreementFromBothViewAndViewModel(bool viewAnswer, bool modelAnswer)
    {
        Assert.IsTrue(Navigate("Main", "ConfirmingPage").Result);
        var page = (ConfirmingPage)_shell.Main.Content!;
        var model = (ConfirmingViewModel)page.DataContext!;
        page.Confirmation.Answer = viewAnswer;
        model.Confirmation.Answer = modelAnswer;

        var result = Navigate("Main", "PageA");

        var approved = viewAnswer && modelAnswer;
        Assert.AreEqual(approved, result.Result);
        Assert.IsNull(result.Error);
        Assert.AreEqual(1, page.Confirmation.Asks);
        Assert.AreEqual(viewAnswer ? 1 : 0, model.Confirmation.Asks);
        Assert.AreEqual(approved ? 1 : 0, page.Confirmation.Leaves);
        if (approved)
            Assert.IsInstanceOfType<PageA>(_shell.Main.Content);
        else
            Assert.AreSame(page, _shell.Main.Content);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task DeferredConfirmationKeepsTheCurrentViewAndIgnoresDuplicateAnswers(bool approved)
    {
        Assert.IsTrue(Navigate("Main", "ConfirmingPage").Result);
        var page = (ConfirmingPage)_shell.Main.Content!;
        var model = (ConfirmingViewModel)page.DataContext!;
        page.Confirmation.Answer = true;
        var pending = _regions.RequestNavigateAsync("Main", "PageA");

        Assert.IsFalse(pending.IsCompleted);
        Assert.AreSame(page, _shell.Main.Content);
        Assert.IsFalse(Navigate("Main", "B").Result);
        Assert.AreEqual(1, model.Confirmation.Asks);
        Assert.AreEqual(0, page.Confirmation.Leaves);

        var answer = model.Confirmation.Pending!;
        answer(approved);
        answer(!approved);

        var result = await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(approved, result.Result);
        Assert.AreEqual(approved ? 1 : 0, page.Confirmation.Leaves);
        if (approved)
            Assert.IsInstanceOfType<PageA>(_shell.Main.Content);
        else
            Assert.AreSame(page, _shell.Main.Content);
    }

    [TestMethod]
    public async Task ApprovalAfterAnExternalActivationDoesNotLeaveTheNewView()
    {
        Assert.IsTrue(Navigate("Main", "ConfirmingPage").Result);
        var page = (ConfirmingPage)_shell.Main.Content!;
        var pending = _regions.RequestNavigateAsync("Main", "PageA");
        Assert.IsFalse(pending.IsCompleted);

        var externallyActivated = new Header();
        var region = _regions.Regions["Main"];
        region.Add(externallyActivated);
        region.Activate(externallyActivated);
        page.Confirmation.Pending!(true);

        var result = await pending.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(result.Result);
        Assert.AreSame(externallyActivated, _shell.Main.Content);
        Assert.AreEqual(0, page.Confirmation.Leaves);
    }

    [TestMethod]
    public void AddToRegionByTargetName()
    {
        _regions.AddToRegion("Top", "Header");
        Assert.IsInstanceOfType<Header>(_shell.Top.Content);
        Assert.ThrowsExactly<ArgumentException>(() => _regions.AddToRegion("Nope", new Header()));
    }

    [TestMethod]
    public void RegionRejectsDuplicatesAndRenames()
    {
        var region = new SingleActiveRegion { Name = "X" };
        var view = new Header();
        region.Add(view, "h");
        Assert.ThrowsExactly<InvalidOperationException>(() => region.Add(view));
        Assert.ThrowsExactly<InvalidOperationException>(() => region.Add(new Header(), "h"));
        Assert.AreSame(view, region.GetView("h"));
        Assert.ThrowsExactly<InvalidOperationException>(() => region.Name = "Y");
        Assert.ThrowsExactly<ArgumentException>(() => _regions.Regions.Add(new Region { Name = "Main" }));
    }
}
