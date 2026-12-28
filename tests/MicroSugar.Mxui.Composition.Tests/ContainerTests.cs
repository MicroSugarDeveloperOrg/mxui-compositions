using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Tests;

public interface IClock { DateTime Now { get; } }
public sealed class FixedClock : IClock { public DateTime Now => new(2026, 11, 23); }
public interface IGreeter { string Greet(); }
public interface IFarewell { string Bye(); }
public sealed class Greeter : IGreeter, IFarewell
{
    public string Greet() => "hi";
    public string Bye() => "bye";
}
public sealed class Unregistered(IClock clock)
{
    public IClock Clock { get; } = clock;
}
public sealed class WithArgument(IClock clock, string label)
{
    public IClock Clock { get; } = clock;
    public string Label { get; } = label;
}

[TestClass]
public sealed class ContainerTests : CompositionTestBase
{
    private static ServiceCollectionContainerExtension Build(Action<IContainerRegistry> register, bool allowUnregistered = true)
    {
        var container = new ServiceCollectionContainerExtension { AllowUnregisteredConcreteTypes = allowUnregistered };
        register(container);
        container.FinalizeExtension();
        return container;
    }

    [TestMethod]
    public void TransientSingletonAndInstanceLifetimes()
    {
        var instance = new FixedClock();
        var container = Build(r => r.Register<IGreeter, Greeter>().RegisterSingleton<IFarewell, Greeter>().RegisterInstance<IClock>(instance));

        Assert.AreNotSame(container.Resolve<IGreeter>(), container.Resolve<IGreeter>());
        Assert.AreSame(container.Resolve<IFarewell>(), container.Resolve<IFarewell>());
        Assert.AreSame(instance, container.Resolve<IClock>());
        Assert.AreSame(container, container.Resolve<IContainerProvider>());
    }

    [TestMethod]
    public void NamedRegistrationsUseKeys()
    {
        var a = new FixedClock();
        var b = new FixedClock();
        var container = Build(r => r.RegisterInstance<IClock>(a, "a").RegisterInstance<IClock>(b, "b"));

        Assert.AreSame(a, container.Resolve<IClock>("a"));
        Assert.AreSame(b, container.Resolve<IClock>("b"));
        Assert.IsTrue(container.IsRegistered<IClock>("a"));
        Assert.IsFalse(container.IsRegistered<IClock>());
        Assert.ThrowsExactly<ContainerResolutionException>(() => container.Resolve<IClock>("c"));
    }

    [TestMethod]
    public void UnregisteredConcreteTypeIsBuiltLikeUnity()
    {
        var container = Build(r => r.RegisterSingleton<IClock, FixedClock>());
        var built = container.Resolve<Unregistered>();
        Assert.AreSame(container.Resolve<IClock>(), built.Clock);
    }

    [TestMethod]
    public void UnregisteredConcreteTypeFailsWhenFallbackIsOff()
    {
        var container = Build(r => r.RegisterSingleton<IClock, FixedClock>(), allowUnregistered: false);
        Assert.ThrowsExactly<ContainerResolutionException>(() => container.Resolve<Unregistered>());
    }

    [TestMethod]
    public void UnregisteredInterfaceThrowsResolutionException()
    {
        var container = Build(_ => { });
        var error = Assert.ThrowsExactly<ContainerResolutionException>(() => container.Resolve<IClock>());
        Assert.AreEqual(typeof(IClock), error.ServiceType);
    }

    [TestMethod]
    public void RegisterManySingletonSharesOneInstance()
    {
        var container = Build(r => r.RegisterManySingleton<Greeter>());
        Assert.AreSame<object>(container.Resolve<IGreeter>(), container.Resolve<IFarewell>());
        Assert.AreSame<object>(container.Resolve<Greeter>(), container.Resolve<IGreeter>());
    }

    [TestMethod]
    public void RegisterManyTransientRegistersAllInterfaces()
    {
        var container = Build(r => r.RegisterMany<Greeter>());
        Assert.IsInstanceOfType<Greeter>(container.Resolve<IGreeter>());
        Assert.IsInstanceOfType<Greeter>(container.Resolve<IFarewell>());
    }

    [TestMethod]
    public void FactoryRegistrationsReceiveTheProvider()
    {
        var container = Build(r => r.RegisterSingleton<IClock, FixedClock>()
            .Register<Unregistered>(c => new Unregistered(c.Resolve<IClock>())));
        Assert.AreSame(container.Resolve<IClock>(), container.Resolve<Unregistered>().Clock);
    }

    [TestMethod]
    public void ResolveWithParameterOverrides()
    {
        var container = Build(r => r.RegisterSingleton<IClock, FixedClock>());
        var built = container.Resolve<WithArgument>((typeof(string), "label"));
        Assert.AreEqual("label", built.Label);
        Assert.AreSame(container.Resolve<IClock>(), built.Clock);
    }

    [TestMethod]
    public void RegisteringAfterFinalizeThrows()
    {
        var container = Build(_ => { });
        Assert.ThrowsExactly<InvalidOperationException>(() => container.Register<IClock, FixedClock>());
    }

    [TestMethod]
    public void ResolvingBeforeFinalizeThrows()
    {
        var container = new ServiceCollectionContainerExtension();
        Assert.ThrowsExactly<InvalidOperationException>(() => container.Resolve<IClock>());
    }

    [TestMethod]
    public void ContainerLocatorPublishesTheBootstrapperContainer()
    {
        var bootstrapper = TestBootstrapper.Start(r => r.RegisterSingleton<IClock, FixedClock>());
        Assert.AreSame(bootstrapper.Container, ContainerLocator.Container);
        Assert.IsInstanceOfType<FixedClock>(ContainerLocator.Container.Resolve<IClock>());
    }
}
