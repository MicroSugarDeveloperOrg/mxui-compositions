using CompositionSample.Events;
using CompositionSample.ViewModels;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace CompositionSample;

/// <summary>
/// Scripted run of the sample (set MXUI_COMPOSITION_SELFTEST to a log file path): navigation, both dialog
/// presentations, ShowDialogAsync and ShowDialogBlocking, driven through the same commands the buttons use.
/// With MXUI_COMPOSITION_SELFTEST_EXIT=1 the run instead closes all windows while the blocking dialog is open
/// and checks that the application still exits. Each step waits a
/// moment so the screen can be captured, then the application exits.
/// </summary>
internal static class SelfTest
{
    public static void StartIfRequested(IMxuiApplication application, IContainerProvider container, ShellViewModel shell)
    {
        var logPath = Environment.GetEnvironmentVariable("MXUI_COMPOSITION_SELFTEST");
        if (string.IsNullOrEmpty(logPath)) return;
        _ = Task.Run(() => RunAsync(application, container, shell, logPath));
    }

    private static async Task RunAsync(IMxuiApplication application, IContainerProvider container, ShellViewModel shell, string logPath)
    {
        var log = new List<string>();
        void Log(string line)
        {
            lock (log) log.Add($"{DateTime.Now:HH:mm:ss.fff} {line}");
            lock (log) File.WriteAllLines(logPath, log);
        }
        var ui = application.Dispatcher;
        var regions = container.Resolve<IRegionManager>();
        string Active() => regions.Regions[RegionNames.Main].ActiveViews.FirstOrDefault()?.GetType().Name ?? "(none)";
        object? ActiveView() => regions.Regions[RegionNames.Main].ActiveViews.FirstOrDefault();

        try
        {
            container.Resolve<IEventAggregator>().GetEvent<StatusEvent>().Subscribe(m => Log($"STATUS {m}"), ThreadOption.PublisherThread, true);
            await Task.Delay(2000);
            Log($"STEP start: main region shows {await ui.InvokeAsync(Active)}");
            var presenter = container.Resolve<MxuiDialogOptions>().NativeDialogPresenter;
            Log($"STEP platform: multi-window = {container.Resolve<MxuiDialogHost>().IsMultiWindowSupported}, native presenter = {presenter.GetType().Name}, ShowDialog blocks = {presenter.BlocksUntilClosed}");
            var home = await ui.InvokeAsync(ActiveView);

            await ui.InvokeAsync(() => shell.GoSettingsCommand.Execute());
            await Task.Delay(1500);
            Log($"STEP settings: main region shows {await ui.InvokeAsync(Active)}");

            await ui.InvokeAsync(() => shell.GoHomeCommand.Execute());
            await Task.Delay(1500);
            Log($"STEP home again: {await ui.InvokeAsync(Active)}, same instance = {ReferenceEquals(home, await ui.InvokeAsync(ActiveView))}");

            // Overlay: ShowDialog returns at once, the callback runs on close.
            await ui.InvokeAsync(() => shell.OverlayDialogCommand.Execute());
            await Task.Delay(2500);
            Log($"STEP overlay open: dialog vm = {ConfirmDialogViewModel.LastOpened?.Title}");
            await ui.InvokeAsync(() => { ConfirmDialogViewModel.LastOpened!.Note = "typed in overlay"; ConfirmDialogViewModel.LastOpened.OkCommand.Execute(); });
            await Task.Delay(1500);

            // Native window. On desktop platforms ShowDialog does not return until closed,
            // so it is started without awaiting and closed from a later dispatcher callback (pumped by the modal loop).
            var nativeOpened = ConfirmDialogViewModel.OpenCount;
            _ = ui.InvokeAsync(() => shell.NativeDialogCommand.Execute());
            for (var i = 0; i < 50 && ConfirmDialogViewModel.OpenCount == nativeOpened; i++) await Task.Delay(100);
            await Task.Delay(2500);
            Log($"STEP native open: dialog vm = {ConfirmDialogViewModel.LastOpened?.Title}");
            // The dialog refuses to close: closing its window must leave it open.
            var dialogHost = container.Resolve<MxuiDialogHost>();
            if (dialogHost.IsMultiWindowSupported)
            {
                var closed = false;
                await ui.InvokeAsync(() =>
                {
                    var window = (Window)dialogHost.GetOwnerWindow()!; // the topmost open dialog
                    window.Closed += (_, _) => closed = true;
                    ConfirmDialogViewModel.RefuseClose = true;
                    window.Close();
                });
                await Task.Delay(1500);
                await ui.InvokeAsync(() => ConfirmDialogViewModel.RefuseClose = false);
                Log($"STEP native close refused: still open = {!closed}");
            }
            await ui.InvokeAsync(() => { ConfirmDialogViewModel.LastOpened!.Note = "typed in native window"; ConfirmDialogViewModel.LastOpened.OkCommand.Execute(); });
            await Task.Delay(1500);

            // ShowDialogAsync: completes after close.
            var asyncOpened = ConfirmDialogViewModel.OpenCount;
            await ui.InvokeAsync(() => shell.AwaitDialogCommand.Execute());
            for (var i = 0; i < 50 && ConfirmDialogViewModel.OpenCount == asyncOpened; i++) await Task.Delay(100);
            await Task.Delay(1500);
            Log("STEP async dialog open");
            await ui.InvokeAsync(() => ConfirmDialogViewModel.LastOpened!.CancelCommand.Execute());
            await Task.Delay(1500);

            // ShowDialogBlocking: returns only after the dialog has closed and its result callback has run.
            // Platforms that cannot process messages inside an event do not support it.
            var host = container.Resolve<MxuiDialogHost>();
            if (!ui.SupportsNestedFrames() || !host.IsMultiWindowSupported)
            {
                Log("STEP blocking dialog skipped: this platform has no blocking dialog loop");
                Log("STEP done");
                return;
            }
            var dialogs = container.Resolve<IDialogService>();
            var order = new List<string>();
            var blockingOpened = ConfirmDialogViewModel.OpenCount;
            _ = ui.InvokeAsync(() =>
            {
                try
                {
                    dialogs.ShowDialogBlocking("Confirm", new DialogParameters { { "Title", "Blocking" }, { "Message", "ShowDialogBlocking" } },
                        r => { lock (order) order.Add("callback " + r.Result); }, DialogWindowNames.Native);
                    lock (order) order.Add("returned");
                }
                catch (Exception error)
                {
                    lock (order) order.Add("threw " + error.GetType().Name);
                }
            });
            for (var i = 0; i < 50 && ConfirmDialogViewModel.OpenCount == blockingOpened; i++) await Task.Delay(100);
            await Task.Delay(1500);
            lock (order) Log($"STEP blocking dialog open: returned early = {order.Contains("returned")}");
            if (Environment.GetEnvironmentVariable("MXUI_COMPOSITION_SELFTEST_EXIT") == "1")
            {
                // Quitting the application while the blocking dialog is open must still end the process.
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Log("STEP process exiting");
                Log("STEP closing all windows while the blocking dialog is open");
                await ui.InvokeAsync(() => application.Windows.CloseAll(force: true));
                await Task.Delay(5000);
                Log("ERROR the application is still running 5 s after its windows closed");
                Environment.Exit(3);
            }
            await ui.InvokeAsync(() => ConfirmDialogViewModel.LastOpened!.OkCommand.Execute());
            await Task.Delay(1500);
            lock (order) Log($"STEP blocking dialog closed: {string.Join(" -> ", order)}");
            Log("STEP done");
        }
        catch (Exception error)
        {
            Log($"ERROR {error}");
        }
        finally
        {
            Environment.Exit(0);
        }
    }
}
