using MicroSugar.Mxui;
namespace CompositionSample;
public static partial class MxuiStartup
{
    public static ApplicationBuilder Create()
    {
        var builder = ApplicationBuilder.UseMxuiApp<App>();
        ConfigurePlatform(builder);
        return builder;
    }

    static partial void ConfigurePlatform(ApplicationBuilder builder);
}
