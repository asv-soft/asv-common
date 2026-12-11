using System;
using System.Threading;
using System.Threading.Tasks;
using Asv.Common;
using Microsoft.Extensions.Logging;
using R3;
using ZLogger;

namespace Asv.IO;

public abstract class MicroserviceBase<TBaseMessage> : AsyncDisposableWithCancel, IMicroservice
    where TBaseMessage : IProtocolMessage
{
    public delegate bool FilterDelegate<TResult, in TMessage>(
        TMessage inputPacket,
        out TResult result
    )
        where TMessage : TBaseMessage;

    private readonly Subject<TBaseMessage> _internalFilteredDeviceMessages = new();
    private readonly IDisposable _sub1;
    private readonly ILogger _loggerBase;

    protected MicroserviceBase(IMicroserviceContext context, string id)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(id);
        Context = context;
        Id = id;
        _loggerBase = context.LoggerFactory.CreateLogger(id);
        _sub1 = context
            .Connection.RxFilterByType<TBaseMessage>()
            .Where(FilterDeviceMessages)
            .Subscribe(_internalFilteredDeviceMessages.AsObserver());
    }

    public string Id { get; }
    public abstract string TypeName { get; }

    public bool IsInit { get; private set; }
    protected IMicroserviceContext Context { get; }

    public async Task Init(CancellationToken cancel = default)
    {
        try
        {
            if (IsInit)
            {
                return;
            }

            _loggerBase.ZLogTrace($"Init microservice {TypeName}[{Id}]");
            await InternalInit(cancel).ConfigureAwait(false);
            IsInit = true;
        }
        catch (Exception ex)
        {
            _loggerBase.ZLogError(ex, $"Error on init microservice {TypeName}[{Id}]");
            throw;
        }
    }

    protected virtual Task InternalInit(CancellationToken cancel)
    {
        return Task.CompletedTask;
    }

    protected abstract void FillMessageBeforeSent(TBaseMessage message);

    protected abstract bool FilterDeviceMessages(TBaseMessage arg);

    protected Observable<TMessage> InternalFilter<TMessage>()
        where TMessage : TBaseMessage
    {
        return _internalFilteredDeviceMessages
            .Where(raw => raw is TMessage)
            .Cast<TBaseMessage, TMessage>();
    }

    protected Observable<TMessage> InternalFilter<TMessage>(Func<TMessage, bool> filter)
        where TMessage : TBaseMessage
    {
        return InternalFilter<TMessage>().Where(filter);
    }

    protected Observable<TMessage> InternalFilterFirstAsync<TMessage>(Func<TMessage, bool> filter)
        where TMessage : TBaseMessage
    {
        return InternalFilter(filter).Take(1);
    }

    protected Observable<TBaseMessage> InternalFilteredDeviceMessages =>
        _internalFilteredDeviceMessages;

    protected ValueTask InternalSend<TMessage>(
        Action<TMessage> fillPacket,
        CancellationToken cancel = default
    )
        where TMessage : TBaseMessage, new()
    {
        ArgumentNullException.ThrowIfNull(fillPacket);
        var packet = new TMessage();
        fillPacket(packet);
        return InternalSend(packet, cancel);
    }

    protected ValueTask InternalSend(TBaseMessage packet, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(packet);

        // _loggerBase.ZLogTrace($"=> send {packet.Name}");
        FillMessageBeforeSent(packet);
        return Context.Connection.Send(packet, cancel);
    }

    protected async Task<TResult> InternalSendAndWaitAnswer<TResult, TMessage>(
        TBaseMessage packet,
        FilterDelegate<TResult, TMessage> filterAndResultGetter,
        int timeoutMs = 1000,
        CancellationToken cancel = default
    )
        where TMessage : TBaseMessage
    {
        cancel.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(filterAndResultGetter);
        _loggerBase.ZLogTrace(
            $"=> Send {packet.Name} and wait for answer {nameof(TResult)} with timeout {timeoutMs} ms"
        );
        using var timeoutCancel = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(timeoutMs),
            Context.TimeProvider
        );
        using var linkedCancel = CancellationTokenSource.CreateLinkedTokenSource(
            cancel,
            DisposeCancel,
            timeoutCancel.Token
        );
        var tcs = new TaskCompletionSource<TResult>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        await using var c1 = linkedCancel
            .Token.Register(() => tcs.TrySetCanceled(), false)
            .ConfigureAwait(false);

        using var subscribe = InternalFilteredDeviceMessages.Subscribe(x =>
        {
            if (x is TMessage msg)
            {
                if (filterAndResultGetter(msg, out var result))
                {
                    tcs.TrySetResult(result);
                }
            }
        });
        await InternalSend(packet, linkedCancel.Token).ConfigureAwait(false);
        var result = await tcs.Task.ConfigureAwait(false);
        _loggerBase.ZLogTrace($"<= ok {packet.Name}<=={result}");
        return result;
    }

    protected async Task<TAnswerPacket> InternalSendAndWaitAnswer<TAnswerPacket>(
        TBaseMessage packet,
        CancellationToken cancel,
        Func<TAnswerPacket, bool>? filter = null,
        int timeoutMs = 1000
    )
        where TAnswerPacket : TBaseMessage, new()
    {
        cancel.ThrowIfCancellationRequested();
        var p = new TAnswerPacket();
        _loggerBase.ZLogTrace($"=> call {p.Name} and wait for answer with timeout {timeoutMs} ms");
        using var timeoutCancel = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(timeoutMs),
            Context.TimeProvider
        );
        using var linkedCancel = CancellationTokenSource.CreateLinkedTokenSource(
            cancel,
            DisposeCancel,
            timeoutCancel.Token
        );
        var tcs = new TaskCompletionSource<TAnswerPacket>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        await using var c1 = linkedCancel
            .Token.Register(() => tcs.TrySetCanceled(), false)
            .ConfigureAwait(false);

        filter ??= _ => true;
        using var subscribe = InternalFilterFirstAsync(filter).Subscribe(v => tcs.TrySetResult(v));
        linkedCancel.Token.ThrowIfCancellationRequested();
        await InternalSend(packet, linkedCancel.Token).ConfigureAwait(false);
        var result = await tcs.Task.ConfigureAwait(false);
        _loggerBase.ZLogTrace($"<= ok {packet.Name}<=={p.Name}");
        return result;
    }

    protected Task<TResult> InternalCall<TResult, TSend, TReceive>(
        Action<TSend> fillPacket,
        FilterDelegate<TResult, TReceive> filterAndResultGetter,
        int attemptCount = 5,
        Action<TSend, int>? fillOnConfirmation = null,
        int timeoutMs = 1000,
        CancellationToken cancel = default
    )
        where TSend : TBaseMessage, new()
        where TReceive : TBaseMessage
    {
        cancel.ThrowIfCancellationRequested();
        var packet = new TSend();
        fillPacket(packet);
        return InternalCall(
            packet,
            filterAndResultGetter,
            attemptCount,
            fillOnConfirmation,
            timeoutMs,
            cancel
        );
    }

    protected async Task<TResult> InternalCall<TResult, TSend, TReceive>(
        TSend packet,
        FilterDelegate<TResult, TReceive> filterAndResultGetter,
        int attemptCount = 5,
        Action<TSend, int>? fillOnConfirmation = null,
        int timeoutMs = 1000,
        CancellationToken cancel = default
    )
        where TSend : TBaseMessage, new()
        where TReceive : TBaseMessage
    {
        cancel.ThrowIfCancellationRequested();
        var currentAttempt = 0;
        var name = packet.Name;
        while (IsRetryCondition())
        {
            if (currentAttempt != 0)
            {
                fillOnConfirmation?.Invoke(packet, currentAttempt);
                _loggerBase.ZLogWarning($"=> replay {currentAttempt} {name}");
            }
            ++currentAttempt;
            try
            {
                return await InternalSendAndWaitAnswer(
                        packet,
                        filterAndResultGetter,
                        timeoutMs,
                        cancel
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                cancel.ThrowIfCancellationRequested();
                if (IsDisposed)
                {
                    throw;
                }
                if (IsRetryCondition())
                {
                    continue;
                }
            }
        }
        _loggerBase.ZLogError($"Timeout to execute '{name}' with {attemptCount} x {timeoutMs} ms'");
        throw new TimeoutException(
            $"Timeout to execute '{name}' with {attemptCount} x {timeoutMs} ms'"
        );
        bool IsRetryCondition() => currentAttempt < attemptCount;
    }

    protected Task<TResult> InternalCall<TResult, TSend, TReceive>(
        Action<TSend> fillPacket,
        Func<TReceive, bool>? filter,
        Func<TReceive, TResult> resultGetter,
        int attemptCount = 5,
        Action<TSend, int>? fillOnConfirmation = null,
        int timeoutMs = 1000,
        CancellationToken cancel = default
    )
        where TSend : TBaseMessage, new()
        where TReceive : TBaseMessage, new()
    {
        cancel.ThrowIfCancellationRequested();
        var packet = new TSend();
        fillPacket(packet);
        return InternalCall(
            packet,
            filter,
            resultGetter,
            attemptCount,
            fillOnConfirmation,
            timeoutMs,
            cancel
        );
    }

    protected async Task<TResult> InternalCall<TResult, TSend, TReceive>(
        TSend packet,
        Func<TReceive, bool>? filter,
        Func<TReceive, TResult> resultGetter,
        int attemptCount = 5,
        Action<TSend, int>? fillOnConfirmation = null,
        int timeoutMs = 1000,
        CancellationToken cancel = default
    )
        where TSend : TBaseMessage, new()
        where TReceive : TBaseMessage, new()
    {
        cancel.ThrowIfCancellationRequested();

        var currentAttempt = 0;
        TReceive? result = default;
        var name = packet.Name;
        while (IsRetryCondition())
        {
            if (currentAttempt != 0)
            {
                fillOnConfirmation?.Invoke(packet, currentAttempt);
                _loggerBase.ZLogWarning($"=> replay {currentAttempt} {name}");
            }
            ++currentAttempt;
            try
            {
                result = await InternalSendAndWaitAnswer(packet, cancel, filter, timeoutMs)
                    .ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException)
            {
                cancel.ThrowIfCancellationRequested();
                if (IsDisposed)
                {
                    throw;
                }
                if (IsRetryCondition())
                {
                    continue;
                }
            }
        }

        if (result != null)
        {
            return resultGetter(result);
        }

        _loggerBase.ZLogError($"Timeout to execute '{name}' with {attemptCount} x {timeoutMs} ms'");
        throw new TimeoutException(
            $"Timeout to execute '{name}' with {attemptCount} x {timeoutMs} ms'"
        );
        bool IsRetryCondition() => currentAttempt < attemptCount;
    }

    #region Dispose

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loggerBase.ZLogTrace($"Dispose {Id}");
            _internalFilteredDeviceMessages.Dispose();
            _sub1.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await CastAndDispose(_internalFilteredDeviceMessages).ConfigureAwait(false);
        await CastAndDispose(_sub1).ConfigureAwait(false);

        await base.DisposeAsyncCore().ConfigureAwait(false);

        return;

        static async ValueTask CastAndDispose(IDisposable resource)
        {
            if (resource is IAsyncDisposable resourceAsyncDisposable)
            {
                await resourceAsyncDisposable.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                resource.Dispose();
            }
        }
    }

    #endregion
}
