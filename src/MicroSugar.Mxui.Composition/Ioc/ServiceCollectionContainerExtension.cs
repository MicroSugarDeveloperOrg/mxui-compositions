using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;

namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>
/// <see cref="IContainerExtension"/> on top of Microsoft.Extensions.DependencyInjection.
/// Named registrations map to keyed services. Everything is registered through annotated
/// <see cref="Type"/> parameters or factories, so the container is trimming/NativeAOT safe.
/// </summary>
public sealed class ServiceCollectionContainerExtension : IContainerExtension, IViewRegistryProvider, IDisposable
{
    private readonly IServiceCollection _services;
    private ServiceProvider? _provider;

    public ServiceCollectionContainerExtension() : this(new ServiceCollection()) { }

    public ServiceCollectionContainerExtension(IServiceCollection services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Views = new ViewRegistry();
        _services.AddSingleton<IContainerExtension>(this);
        _services.AddSingleton<IContainerProvider>(this);
        _services.AddSingleton<IContainerRegistry>(this);
        _services.AddSingleton(Views);
    }

    /// <summary>
    /// Unity (a container often used with Prism 8) builds unregistered concrete classes on demand;
    /// Microsoft DI does not. When true (default), <c>Resolve</c> of an unregistered non-abstract class
    /// falls back to constructing it with constructor injection.
    /// </summary>
    public bool AllowUnregisteredConcreteTypes { get; set; } = true;

    /// <summary>The underlying service collection, for <c>Add…</c> extension methods of other libraries.
    /// Only valid before <see cref="FinalizeExtension"/>.</summary>
    public IServiceCollection Services => _provider is null ? _services : throw Finalized();

    /// <summary>The built provider (after <see cref="FinalizeExtension"/>).</summary>
    public IServiceProvider ServiceProvider => _provider ?? throw NotFinalized();

    /// <inheritdoc />
    public ViewRegistry Views { get; }

    public bool IsFinalized => _provider is not null;

    public void FinalizeExtension()
    {
        if (_provider is not null) return;
        _provider = _services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = false });
    }

    public void Dispose() => _provider?.Dispose();

    // ------------------------------------------------------------------ registration

    public IContainerRegistry RegisterInstance(Type type, object instance)
    { Add().AddSingleton(type, instance); return this; }

    public IContainerRegistry RegisterInstance(Type type, object instance, string name)
    { Add().AddKeyedSingleton(type, name, instance); return this; }

    public IContainerRegistry RegisterSingleton(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to)
    { Add().AddSingleton(from, to); return this; }

    public IContainerRegistry RegisterSingleton(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to, string name)
    { Add().AddKeyedSingleton(from, name, to); return this; }

    public IContainerRegistry RegisterSingleton(Type type, Func<object> factoryMethod)
    { Add().AddSingleton(type, _ => factoryMethod()); return this; }

    public IContainerRegistry RegisterSingleton(Type type, Func<IContainerProvider, object> factoryMethod)
    { Add().AddSingleton(type, _ => factoryMethod(this)); return this; }

    public IContainerRegistry RegisterManySingleton([DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] Type type, params Type[] serviceTypes)
    {
        var services = Add();
        services.AddSingleton(type, type);
        foreach (var serviceType in ServiceTypesOf(type, serviceTypes))
            if (serviceType != type) services.AddSingleton(serviceType, sp => sp.GetRequiredService(type));
        return this;
    }

    public IContainerRegistry Register(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to)
    { Add().AddTransient(from, to); return this; }

    public IContainerRegistry Register(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to, string name)
    { Add().AddKeyedTransient(from, name, to); return this; }

    public IContainerRegistry Register(Type type, Func<object> factoryMethod)
    { Add().AddTransient(type, _ => factoryMethod()); return this; }

    public IContainerRegistry Register(Type type, Func<IContainerProvider, object> factoryMethod)
    { Add().AddTransient(type, _ => factoryMethod(this)); return this; }

    public IContainerRegistry RegisterMany([DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] Type type, params Type[] serviceTypes)
    {
        var services = Add();
        foreach (var serviceType in ServiceTypesOf(type, serviceTypes)) services.AddTransient(serviceType, type);
        return this;
    }

    public IContainerRegistry RegisterScoped(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to)
    { Add().AddScoped(from, to); return this; }

    public IContainerRegistry RegisterScoped(Type type, Func<object> factoryMethod)
    { Add().AddScoped(type, _ => factoryMethod()); return this; }

    public IContainerRegistry RegisterScoped(Type type, Func<IContainerProvider, object> factoryMethod)
    { Add().AddScoped(type, _ => factoryMethod(this)); return this; }

    public bool IsRegistered(Type type) =>
        _services.Any(d => !d.IsKeyedService && d.ServiceType == type);

    public bool IsRegistered(Type type, string name) =>
        _services.Any(d => d.IsKeyedService && d.ServiceType == type && Equals(d.ServiceKey, name));

    // ------------------------------------------------------------------ resolution

    public object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type) => Resolve(type, Array.Empty<(Type, object)>());

    public object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type, params (Type Type, object Instance)[] parameters)
    {
        var provider = ServiceProvider;
        try
        {
            if (parameters is { Length: > 0 })
                return ActivatorUtilities.CreateInstance(provider, type, parameters.Select(p => p.Instance).ToArray());
            var service = provider.GetService(type);
            if (service is not null) return service;
            if (AllowUnregisteredConcreteTypes && IsConstructible(type) && !IsRegistered(type))
                return ActivatorUtilities.CreateInstance(provider, type);
        }
        catch (Exception error) when (error is not ContainerResolutionException)
        {
            throw new ContainerResolutionException(type, null, error);
        }
        throw new ContainerResolutionException(type, null, null);
    }

    public object Resolve(Type type, string name)
    {
        var provider = ServiceProvider;
        try
        {
            var service = provider.GetKeyedService(type, name);
            if (service is not null) return service;
        }
        catch (Exception error)
        {
            throw new ContainerResolutionException(type, name, error);
        }
        throw new ContainerResolutionException(type, name, null);
    }

    public object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type, string name, params (Type Type, object Instance)[] parameters)
    {
        if (parameters is not { Length: > 0 }) return Resolve(type, name);
        // Microsoft DI cannot pass extra arguments to a keyed registration; build the named type directly.
        var descriptor = _services.LastOrDefault(d => d.IsKeyedService && d.ServiceType == type && Equals(d.ServiceKey, name))
            ?? throw new ContainerResolutionException(type, name, null);
        if (descriptor.KeyedImplementationType is not { } implementation)
            throw new ContainerResolutionException(type, name, new NotSupportedException("Parameter overrides need a type registration, not an instance or factory."));
        return CreateKeyedImplementation(implementation, parameters);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "Keyed implementation types were registered through an annotated Type parameter, so their public constructors are preserved.")]
    private object CreateKeyedImplementation(Type implementation, (Type Type, object Instance)[] parameters) =>
        ActivatorUtilities.CreateInstance(ServiceProvider, implementation, parameters.Select(p => p.Instance).ToArray());

    // ------------------------------------------------------------------ helpers

    private IServiceCollection Add() => _provider is null ? _services : throw Finalized();

    private static IEnumerable<Type> ServiceTypesOf([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type type, Type[] serviceTypes) =>
        serviceTypes is { Length: > 0 } ? serviceTypes : type.GetInterfaces();

    private static bool IsConstructible(Type type) =>
        type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && !typeof(Delegate).IsAssignableFrom(type);

    private static InvalidOperationException Finalized() => new(
        "The container has already been built. Register types in RegisterTypes / IModule.RegisterTypes, before FinalizeExtension.");

    private static InvalidOperationException NotFinalized() => new(
        "The container has not been built yet. Resolve types after FinalizeExtension (for example in OnInitialized).");
}
