using CompositionSample.ViewModels;
using CompositionSample.Views;
using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Modularity;
using MicroSugar.Mxui.Composition.Regions;

namespace CompositionSample.Events
{
    /// <summary>Status-line messages (Prism-style PubSubEvent).</summary>
    public sealed class StatusEvent : PubSubEvent<string> { }
}

namespace CompositionSample.Modules
{
    /// <summary>A module that contributes the status bar through view discovery.</summary>
    public sealed class StatusModule : IModule
    {
        public void RegisterTypes(IContainerRegistry containerRegistry)
            => containerRegistry.RegisterForNavigation<StatusBarView, StatusBarViewModel>();

        public void OnInitialized(IContainerProvider containerProvider)
            => containerProvider.Resolve<IRegionManager>().RegisterViewWithRegion(RegionNames.Status, nameof(StatusBarView));
    }
}
