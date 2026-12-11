using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Asv.IO;

public class TcpClientProtocolPortConfig(Uri connectionString)
    : ProtocolPortConfig(connectionString)
{
    public static TcpClientProtocolPortConfig CreateDefault() =>
        new(new Uri($"{TcpClientProtocolPort.Scheme}://127.0.0.1:7341"));

    public override object Clone() => new TcpClientProtocolPortConfig(AsUri());
}

public class TcpClientProtocolPort : ProtocolPort<TcpClientProtocolPortConfig>
{
    public const string Scheme = "tcp";
    public static readonly PortTypeInfo Info = new(Scheme, "Tcp client port");

    private readonly TcpClientProtocolPortConfig _config;
    private readonly IProtocolContext _context;
    private readonly IPEndPoint _remoteEndpoint;
    private TcpSocketProtocolEndpoint? _endpoint;
    private Socket? _socket;

    public TcpClientProtocolPort(
        TcpClientProtocolPortConfig config,
        IProtocolContext context,
        IStatisticHandler statistic
    )
        : base(
            ProtocolHelper.NormalizeId($"{Scheme}_{config.Host}_{config.Port}"),
            config,
            context,
            true,
            statistic
        )
    {
        _config = config;
        _context = context;
        _remoteEndpoint = _config.CheckAndGetLocalHost();
        ArgumentNullException.ThrowIfNull(config);
    }

    protected override string DefaultDisplayName =>
        ProtocolConnectionDisplay.Network("TCP", _config);

    public override PortTypeInfo TypeInfo => Info;

    protected override void InternalSafeDisable()
    {
        if (_socket != null)
        {
            _socket.Dispose();
            _socket = null;
        }
        if (_endpoint != null)
        {
            _endpoint.Dispose();
            _endpoint = null;
        }
    }

    protected override void InternalSafeEnable(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        token.ThrowIfCancellationRequested();
        _socket.Connect(_remoteEndpoint);
        token.ThrowIfCancellationRequested();
        _socket.SendBufferSize = _config.WriteBufferSize;
        _socket.SendTimeout = _config.WriteTimeout;
        _socket.ReceiveBufferSize = _config.ReadBufferSize;
        _socket.ReceiveTimeout = _config.ReadTimeout;

        _endpoint = new TcpClientSocketProtocolEndpoint(
            _socket,
            ProtocolHelper.NormalizeId($"{Id}_{_socket.RemoteEndPoint}"),
            _config,
            InternalCreateParsers(),
            _context,
            StatisticHandler
        );
        token.ThrowIfCancellationRequested();
        InternalAddEndpoint(_endpoint, token);
    }

    #region Dispose

    protected override void Dispose(bool disposing)
    {
        InternalSafeDisable();
        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        InternalSafeDisable();
        await base.DisposeAsyncCore().ConfigureAwait(false);
    }

    #endregion
}

public static class TcpClientProtocolPortHelper
{
    public static IProtocolPort AddTcpClientPort(
        this IProtocolRouter src,
        Action<TcpClientProtocolPortConfig> edit
    )
    {
        var cfg = TcpClientProtocolPortConfig.CreateDefault();
        edit(cfg);
        return src.AddPort(cfg.AsUri());
    }

    public static void RegisterTcpClientPort(this IProtocolPortBuilder builder)
    {
        builder.Register(
            TcpClientProtocolPort.Info,
            (cs, context, stat) =>
                new TcpClientProtocolPort(new TcpClientProtocolPortConfig(cs), context, stat)
        );
    }
}
