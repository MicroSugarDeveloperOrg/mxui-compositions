using System.Diagnostics.CodeAnalysis;

namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>
/// Registration side of the container (Prism 8: <c>Prism.Ioc.IContainerRegistry</c>).
/// All registrations must happen before the container is finalized (see
/// <see cref="IContainerExtension.FinalizeExtension"/>): Microsoft.Extensions.DependencyInjection cannot
/// add registrations to a built provider, unlike Unity.
/// </summary>
public interface IContainerRegistry
{
    IContainerRegistry RegisterInstance(Type type, object instance);
    IContainerRegistry RegisterInstance(Type type, object instance, string name);

    IContainerRegistry RegisterSingleton(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to);
    IContainerRegistry RegisterSingleton(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to, string name);
    IContainerRegistry RegisterSingleton(Type type, Func<object> factoryMethod);
    IContainerRegistry RegisterSingleton(Type type, Func<IContainerProvider, object> factoryMethod);
    IContainerRegistry RegisterManySingleton([DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] Type type, params Type[] serviceTypes);

    IContainerRegistry Register(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to);
    IContainerRegistry Register(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to, string name);
    IContainerRegistry Register(Type type, Func<object> factoryMethod);
    IContainerRegistry Register(Type type, Func<IContainerProvider, object> factoryMethod);
    IContainerRegistry RegisterMany([DynamicallyAccessedMembers(TypeAccess.ConstructorsAndInterfaces)] Type type, params Type[] serviceTypes);

    IContainerRegistry RegisterScoped(Type from, [DynamicallyAccessedMembers(TypeAccess.Constructors)] Type to);
    IContainerRegistry RegisterScoped(Type type, Func<object> factoryMethod);
    IContainerRegistry RegisterScoped(Type type, Func<IContainerProvider, object> factoryMethod);

    bool IsRegistered(Type type);
    bool IsRegistered(Type type, string name);
}

/// <summary>Trimming/AOT annotations shared by the registration API.</summary>
internal static class TypeAccess
{
    public const DynamicallyAccessedMemberTypes Constructors = DynamicallyAccessedMemberTypes.PublicConstructors;
    public const DynamicallyAccessedMemberTypes ConstructorsAndInterfaces =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.Interfaces;
}
