using System.Diagnostics.CodeAnalysis;

namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>Resolution side of the container (Prism 8: <c>Prism.Ioc.IContainerProvider</c>).</summary>
public interface IContainerProvider
{
    object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type);
    object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type, params (Type Type, object Instance)[] parameters);
    object Resolve(Type type, string name);
    object Resolve([DynamicallyAccessedMembers(TypeAccess.Constructors)] Type type, string name, params (Type Type, object Instance)[] parameters);
}

/// <summary>Both sides plus the lifecycle hook (Prism 8: <c>Prism.Ioc.IContainerExtension</c>).</summary>
public interface IContainerExtension : IContainerProvider, IContainerRegistry
{
    /// <summary>Builds the underlying service provider. Registrations after this call throw.</summary>
    void FinalizeExtension();

    /// <summary>True once <see cref="FinalizeExtension"/> has run.</summary>
    bool IsFinalized { get; }
}

/// <summary>Thrown when a type cannot be resolved (Prism 8: <c>Prism.Ioc.ContainerResolutionException</c>).</summary>
public sealed class ContainerResolutionException : Exception
{
    public ContainerResolutionException(Type serviceType, string? serviceName, Exception? innerException)
        : base(BuildMessage(serviceType, serviceName, innerException), innerException)
    {
        ServiceType = serviceType;
        ServiceName = serviceName;
    }

    public Type ServiceType { get; }
    public string? ServiceName { get; }

    private static string BuildMessage(Type type, string? name, Exception? inner) =>
        $"Cannot resolve '{type.FullName}'{(name is null ? string.Empty : $" with name '{name}'")}"
        + (inner is null ? ": it is not registered." : $": {inner.Message}");
}
