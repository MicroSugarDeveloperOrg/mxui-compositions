using System.Diagnostics.CodeAnalysis;

namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>Generic registration helpers (Prism 8: <c>Prism.Ioc.IContainerRegistryExtensions</c>).</summary>
public static class IContainerRegistryExtensions
{
    public static IContainerRegistry RegisterInstance<TInterface>(this IContainerRegistry registry, TInterface instance) where TInterface : notnull
        => registry.RegisterInstance(typeof(TInterface), instance);

    public static IContainerRegistry RegisterInstance<TInterface>(this IContainerRegistry registry, TInterface instance, string name) where TInterface : notnull
        => registry.RegisterInstance(typeof(TInterface), instance, name);

    public static IContainerRegistry RegisterSingleton<TFrom, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TTo>(this IContainerRegistry registry) where TTo : TFrom
        => registry.RegisterSingleton(typeof(TFrom), typeof(TTo));

    public static IContainerRegistry RegisterSingleton<TFrom, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TTo>(this IContainerRegistry registry, string name) where TTo : TFrom
        => registry.RegisterSingleton(typeof(TFrom), typeof(TTo), name);

    public static IContainerRegistry RegisterSingleton<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerRegistry registry)
        => registry.RegisterSingleton(typeof(T), typeof(T));

    public static IContainerRegistry RegisterSingleton(this IContainerRegistry registry, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type)
        => registry.RegisterSingleton(type, type);

    public static IContainerRegistry RegisterSingleton<T>(this IContainerRegistry registry, Func<object> factoryMethod)
        => registry.RegisterSingleton(typeof(T), factoryMethod);

    public static IContainerRegistry RegisterSingleton<T>(this IContainerRegistry registry, Func<IContainerProvider, object> factoryMethod)
        => registry.RegisterSingleton(typeof(T), factoryMethod);

    public static IContainerRegistry RegisterManySingleton<[DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] T>(this IContainerRegistry registry, params Type[] serviceTypes)
        => registry.RegisterManySingleton(typeof(T), serviceTypes);

    public static IContainerRegistry Register<TFrom, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TTo>(this IContainerRegistry registry) where TTo : TFrom
        => registry.Register(typeof(TFrom), typeof(TTo));

    public static IContainerRegistry Register<TFrom, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TTo>(this IContainerRegistry registry, string name) where TTo : TFrom
        => registry.Register(typeof(TFrom), typeof(TTo), name);

    public static IContainerRegistry Register<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerRegistry registry)
        => registry.Register(typeof(T), typeof(T));

    public static IContainerRegistry Register<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerRegistry registry, string name)
        => registry.Register(typeof(T), typeof(T), name);

    public static IContainerRegistry Register(this IContainerRegistry registry, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type)
        => registry.Register(type, type);

    public static IContainerRegistry Register(this IContainerRegistry registry, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type, string name)
        => registry.Register(type, type, name);

    public static IContainerRegistry Register<T>(this IContainerRegistry registry, Func<object> factoryMethod)
        => registry.Register(typeof(T), factoryMethod);

    public static IContainerRegistry Register<T>(this IContainerRegistry registry, Func<IContainerProvider, object> factoryMethod)
        => registry.Register(typeof(T), factoryMethod);

    public static IContainerRegistry RegisterMany<[DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] T>(this IContainerRegistry registry, params Type[] serviceTypes)
        => registry.RegisterMany(typeof(T), serviceTypes);

    public static IContainerRegistry RegisterScoped<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerRegistry registry)
        => registry.RegisterScoped(typeof(T), typeof(T));

    public static IContainerRegistry RegisterScoped<TFrom, [DynamicallyAccessedMembers(TypeAccess.Constructors)] TTo>(this IContainerRegistry registry) where TTo : TFrom
        => registry.RegisterScoped(typeof(TFrom), typeof(TTo));

    public static IContainerRegistry RegisterScoped<T>(this IContainerRegistry registry, Func<IContainerProvider, object> factoryMethod)
        => registry.RegisterScoped(typeof(T), factoryMethod);

    public static bool IsRegistered<T>(this IContainerRegistry registry) => registry.IsRegistered(typeof(T));

    public static bool IsRegistered<T>(this IContainerRegistry registry, string name) => registry.IsRegistered(typeof(T), name);
}

/// <summary>Generic resolution helpers (Prism 8: <c>Prism.Ioc.IContainerProviderExtensions</c>).</summary>
public static class IContainerProviderExtensions
{
    public static T Resolve<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerProvider provider)
        => (T)provider.Resolve(typeof(T));

    public static T Resolve<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerProvider provider, params (Type Type, object Instance)[] parameters)
        => (T)provider.Resolve(typeof(T), parameters);

    public static T Resolve<T>(this IContainerProvider provider, string name)
        => (T)provider.Resolve(typeof(T), name);

    public static T Resolve<[DynamicallyAccessedMembers(TypeAccess.Constructors)] T>(this IContainerProvider provider, string name, params (Type Type, object Instance)[] parameters)
        => (T)provider.Resolve(typeof(T), name, parameters);
}
