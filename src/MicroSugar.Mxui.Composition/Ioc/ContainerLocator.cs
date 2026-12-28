namespace MicroSugar.Mxui.Composition.Ioc;

/// <summary>Application-wide access to the container (Prism 8: <c>Prism.Ioc.ContainerLocator</c>).</summary>
public static class ContainerLocator
{
    private static Lazy<IContainerExtension>? _lazyContainer;
    private static IContainerExtension? _current;

    /// <summary>The current container extension, created on first access from the registered factory.</summary>
    public static IContainerExtension Current =>
        _current ??= _lazyContainer?.Value
            ?? throw new InvalidOperationException("No container has been set. Call ContainerLocator.SetContainerExtension first.");

    /// <summary>The current container as a provider (Prism: <c>ContainerLocator.Container</c>).</summary>
    public static IContainerProvider Container => Current;

    /// <summary>True when a container factory or instance has been set.</summary>
    public static bool IsSet => _current is not null || _lazyContainer is not null;

    /// <summary>Sets the factory used to create the container; ignored when a container already exists.</summary>
    public static void SetContainerExtension(Func<IContainerExtension> factory)
    {
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        if (_current is not null) return;
        _lazyContainer = new Lazy<IContainerExtension>(factory);
    }

    /// <summary>Clears the container. Intended for tests and for restarting a bootstrapper.</summary>
    public static void ResetContainer()
    {
        _current = null;
        _lazyContainer = null;
    }
}
