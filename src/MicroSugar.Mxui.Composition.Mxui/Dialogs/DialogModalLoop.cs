namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>Connects a platform's nested event loop to the lifetime of a modal dialog.</summary>
public static class DialogModalLoop
{
    /// <summary>Presents the dialog, runs the supplied loop while the window is open, and requests that
    /// the loop exit when the window closes. The loop can poll <c>isClosed</c>, supply an exit action, or both.</summary>
    public static void Run(IDialogWindow window, Action<Func<bool>> runLoop, Action? exitLoop = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(runLoop);

        var closed = false;
        var running = false;
        void OnClosed(object? sender, EventArgs args)
        {
            if (closed) return;
            closed = true;
            if (running) exitLoop?.Invoke();
        }

        window.Closed += OnClosed;
        try
        {
            window.ShowDialog();
            if (closed) return;
            running = true;
            runLoop(() => closed);
            if (!closed) throw new DialogException("The platform exited its modal loop before the dialog closed.");
        }
        finally
        {
            window.Closed -= OnClosed;
        }
    }

    private static IMxuiDispatcher? Dispatcher => MxuiDialogHost.Application?.Dispatcher;

    /// <summary>The platform can process messages inside an event.</summary>
    internal static bool IsSupported => Dispatcher?.SupportsNestedFrames() == true;

    /// <summary>Presents the dialog and processes messages until it has closed. Returns false when the application ends first.</summary>
    internal static bool Run(IDialogWindow window, Action present)
    {
        var frame = new DispatcherFrame(); var closed = false;
        void OnClosed(object? sender, EventArgs args) { closed = true; frame.Continue = false; }
        window.Closed += OnClosed;
        try
        {
            present();
            if (closed) return true;
            // Refused while a frame is being drawn; the caller must not be left with a dialog it does not know about.
            try { Dispatcher!.PushFrame(frame); }
            catch { window.Close(); throw; }
            return closed;
        }
        finally { window.Closed -= OnClosed; }
    }
}
