using System.ComponentModel;
using System.Diagnostics;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

internal sealed class DialogCloseConfirmation(IDialogWindow window, IDialogAwareAsync guard, SynchronizationContext uiContext)
{
    private bool _pending;
    private IDialogResult? _queuedResult;
    private bool _replaying;
    private bool _closed;
    private CancelEventArgs? _replayArgs;

    public void RequestClose(IDialogResult result) => QueueConfirmation(result);

    public void OnClosing(object? sender, CancelEventArgs args)
    {
        if (_replaying)
        {
            _replayArgs = args;
            return;
        }
        if (_closed || args.Cancel) return;

        args.Cancel = true;
        QueueConfirmation(null);
    }

    public void OnClosed()
    {
        _closed = true;
        _queuedResult = null;
    }

    private void QueueConfirmation(IDialogResult? result)
    {
        if (_closed || _replaying) return;
        if (_pending)
        {
            // A title-bar close carries no result and must not displace a view-model request.
            if (result is not null) _queuedResult = result;
            return;
        }

        _pending = true;
        // Defer past Closing and any overlay deferral. RequestClose also reaches the guard
        // before asking the host to close, including hosts with noncancelable programmatic close.
        uiContext.Post(_ => BeginConfirmation(result), null);
    }

    private void BeginConfirmation(IDialogResult? result)
    {
        if (_closed) return;

        // Some platform dispatchers execute on the UI thread without installing a context.
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try { _ = ConfirmAsync(result); }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    private async Task ConfirmAsync(IDialogResult? result)
    {
        var approved = false;
        try
        {
            approved = await guard.CanCloseDialogAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Trace.TraceError("Dialog close confirmation failed: {0}", error);
        }

        uiContext.Post(_ => CompleteConfirmation(approved, result), null);
    }

    private void CompleteConfirmation(bool approved, IDialogResult? result)
    {
        if (_closed) return;
        var queued = _queuedResult;
        _queuedResult = null;
        if (!approved)
        {
            _pending = false;
            if (queued is not null) QueueConfirmation(queued);
            return;
        }

        result = queued ?? result;
        var previousResult = window.Result;
        if (result is not null) window.Result = result;
        _replaying = true;
        try { window.Close(); }
        finally
        {
            // Another Closing subscriber can still veto the replay.
            if (!_closed && (_replayArgs is null || _replayArgs.Cancel)) window.Result = previousResult;
            _replayArgs = null;
            _replaying = false;
            _pending = false;
        }
    }
}
