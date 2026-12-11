using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Asv.IO
{
    public class TcpClientPort : PortBase
    {
        private readonly TcpPortConfig _cfg;
        private TcpClient? _tcp;
        private CancellationTokenSource? _stop;
        private DateTime _lastData;
        private static int _counter;

        public TcpClientPort(
            TcpPortConfig cfg,
            TimeProvider? timeProvider = null,
            ILogger? logger = null
        )
            : base(timeProvider, logger)
        {
            _cfg = cfg;
        }

        public override PortType PortType { get; } = PortType.Tcp;

        public override string PortLogName => _cfg.ToString();

        protected override async Task InternalSend(
            ReadOnlyMemory<byte> data,
            CancellationToken cancel
        )
        {
            if (_tcp == null || _tcp.Connected == false)
            {
                return;
            }

            await _tcp.GetStream().WriteAsync(data, cancel).ConfigureAwait(false);
        }

        protected override Task InternalSend(byte[] data, int count, CancellationToken cancel)
        {
            if (_tcp == null || _tcp.Connected == false)
            {
                return Task.CompletedTask;
            }

            return _tcp.GetStream().WriteAsync(data, 0, count, cancel);
        }

        protected override void InternalStop()
        {
            _tcp?.Close();
            _tcp?.Dispose();
            _tcp = null;
            _stop?.Cancel(false);
            _stop?.Dispose();
            _stop = null;
        }

        protected override void InternalStart()
        {
            _counter++;
            InternalStop();
            _tcp = new TcpClient();
            _tcp.Connect(_cfg.Host ?? throw new InvalidOperationException(), _cfg.Port);
            _stop = new CancellationTokenSource();
            var recvThread = new Thread(ListenAsync)
            {
                Name = "TCP_C" + _counter,
                IsBackground = true,
            };
            _stop.Token.Register(() =>
            {
                try
                {
                    _tcp?.Close();
                    _tcp?.Dispose();
                }
                catch (Exception)
                {
                    Debug.Assert(false, "Unexpected protocol or transport failure.");

                    // ignore
                }
            });
            recvThread.Start(_stop);
        }

        private async void ListenAsync(object? obj)
        {
            if (obj is CancellationTokenSource == false)
            {
                throw new InvalidOperationException();
            }

            var cancellationTokenSource = (CancellationTokenSource)obj;
            try
            {
                while (cancellationTokenSource.IsCancellationRequested == false)
                {
                    var tcp = _tcp;
                    if (tcp == null)
                    {
                        break;
                    }

                    if (_cfg.ReconnectTimeout != 0)
                    {
                        if ((DateTime.Now - _lastData).TotalMilliseconds > _cfg.ReconnectTimeout)
                        {
                            await tcp.GetStream()
                                .WriteAsync([], 0, 0, cancellationTokenSource.Token)
                                .ConfigureAwait(false);
                        }
                    }
                    if (tcp.Available != 0)
                    {
                        _lastData = DateTime.Now;
                        var buff = new byte[tcp.Available];
                        var readed = await tcp.GetStream()
                            .ReadAsync(buff, 0, buff.Length, cancellationTokenSource.Token)
                            .ConfigureAwait(false);
                        Debug.Assert(readed == buff.Length, "Expected: readed == buff.Length");
                        if (readed != 0)
                        {
                            InternalOnData(buff);
                        }
                    }
                    else
                    {
                        await Task.Delay(30, cancellationTokenSource.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (SocketException ex)
            {
                if (ex.SocketErrorCode == SocketError.Interrupted)
                {
                    return;
                }

                InternalOnError(ex);
            }
            catch (ThreadAbortException)
            {
                Debug.Assert(false, "Unexpected protocol or transport failure.");

                // ignore
            }
            catch (Exception e)
            {
                InternalOnError(e);
            }
        }

        public override string ToString()
        {
            try
            {
                return $"TCP\\IP Client      {_tcp?.Client?.LocalEndPoint}:\n"
                    + $"Reconnect timeout   {_cfg.ReconnectTimeout} ms\n"
                    + $"Remote server       {_cfg.Host}:{_cfg.Port}";
            }
            catch (Exception)
            {
                return $"TCP\\IP Client      \n"
                    + $"Reconnect timeout   {_cfg.ReconnectTimeout} ms\n"
                    + $"Remote server       {_cfg.Host}:{_cfg.Port}";
            }
        }

        #region Dispose

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tcp?.Close();
                _tcp?.Dispose();
                _tcp = null;
                _stop?.Cancel(false);
                _stop?.Dispose();
                _stop = null;
            }

            base.Dispose(disposing);
        }

        protected override async ValueTask DisposeAsyncCore()
        {
            if (_tcp != null)
            {
                _tcp.Close();
                await CastAndDispose(_tcp).ConfigureAwait(false);
                _tcp = null;
            }

            if (_stop != null)
            {
                _stop.Cancel(false);
                await CastAndDispose(_stop).ConfigureAwait(false);
                _stop = null;
            }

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
}
