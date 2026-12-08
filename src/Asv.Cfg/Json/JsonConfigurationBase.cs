using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using R3;

namespace Asv.Cfg;

/// <summary>
/// Provides a base implementation for JSON-backed configuration stores.
/// </summary>
public abstract class JsonConfigurationBase : ConfigurationBase
{
    private readonly ConcurrentDictionary<string, JToken> _values;
    private readonly Subject<Unit> _onNeedToSave = new();
    private readonly JsonSerializer _serializer;
    private readonly Lock _sync = new();
    private readonly bool _sortKeysInFile;
    private readonly IDisposable _saveSubscribe;
    private readonly bool _deferredFlush;
    private long _changeVersion;
    private long _savedVersion;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonConfigurationBase"/> class.
    /// </summary>
    /// <param name="loadCallback">The callback that opens a stream for loading configuration data.</param>
    /// <param name="flushToFileDelayMs">The optional delay used to defer saves.</param>
    /// <param name="sortKeysInFile">A value indicating whether keys are sorted when saved.</param>
    /// <param name="timeProvider">The time provider used for deferred saves.</param>
    /// <param name="logger">The optional logger.</param>
    protected JsonConfigurationBase(
        Func<Stream> loadCallback,
        TimeSpan? flushToFileDelayMs = null,
        bool sortKeysInFile = false,
        TimeProvider? timeProvider = null,
        ILogger? logger = null
    )
        : base(logger)
    {
        _sortKeysInFile = sortKeysInFile;
        _serializer = JsonHelper.CreateDefaultJsonSerializer();
        _serializer.Converters.Add(new StringEnumConverter());

        timeProvider ??= TimeProvider.System;
        _deferredFlush = flushToFileDelayMs != null;
        _saveSubscribe =
            flushToFileDelayMs == null
                ? _onNeedToSave.Subscribe(InternalSaveChanges)
                : _onNeedToSave
                    .ThrottleLast(flushToFileDelayMs.Value, timeProvider)
                    .Subscribe(InternalSaveChanges, x => InternalSaveChanges(Unit.Default));

        using var stream = loadCallback();
        using var reader = new StreamReader(stream);
        _values = new ConcurrentDictionary<string, JToken>(ConfigurationMixin.DefaultKeyComparer);
        using var jsonReader = new JsonTextReader(reader);
        if (jsonReader.Read())
        {
            while (jsonReader.TokenType == JsonToken.Comment && jsonReader.Read()) { }
            if (jsonReader.TokenType != JsonToken.StartObject)
            {
                throw new ConfigurationException("Configuration JSON must be an object.");
            }
            while (jsonReader.Read())
            {
                if (jsonReader.TokenType == JsonToken.Comment)
                {
                    continue;
                }
                if (jsonReader.TokenType == JsonToken.EndObject)
                {
                    break;
                }
                if (jsonReader.TokenType != JsonToken.PropertyName)
                {
                    throw new ConfigurationException("Expected a configuration key.");
                }
                var key = (string)jsonReader.Value!;
                if (_values.ContainsKey(key))
                {
                    throw new ConfigurationException($"Conflicting configuration key: '{key}'.");
                }
                if (!jsonReader.Read())
                {
                    throw new ConfigurationException($"Missing value for configuration key '{key}'.");
                }
                var value = JToken.ReadFrom(jsonReader);
                _values.TryAdd(key, value);
            }
            if (jsonReader.TokenType != JsonToken.EndObject)
            {
                throw new ConfigurationException("Configuration JSON is incomplete.");
            }
        }
    }

    /// <summary>
    /// Gets the number of configuration values currently loaded.
    /// </summary>
    protected int Count => _values.Count;

    /// <inheritdoc />
    protected override IEnumerable<string> InternalSafeGetAvailableParts() => _values.Keys;

    /// <inheritdoc />
    protected override bool InternalSafeExist(string key) => _values.ContainsKey(key);

    /// <inheritdoc />
    protected override TPocoType InternalSafeGet<TPocoType>(
        string key,
        Lazy<TPocoType> defaultValue
    )
    {
        if (_values.TryGetValue(key, out var value))
        {
            return value.ToObject<TPocoType>() ?? throw new InvalidOperationException();
        }

        var inst = defaultValue.Value;
        Set(key, inst);
        return inst;
    }

    /// <inheritdoc />
    protected override void InternalSafeSave<TPocoType>(string key, TPocoType value)
    {
        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream);
        using var jsonTextWriter = new JsonTextWriter(writer);
        jsonTextWriter.Formatting = _serializer.Formatting;
        _serializer.Serialize(jsonTextWriter, value, typeof(TPocoType));
        writer.Flush();
        stream.Position = 0;
        using var jsonReader = new JsonTextReader(new StreamReader(stream));
        var jValue =
            _serializer.Deserialize<JToken>(jsonReader) ?? throw new InvalidOperationException();
        _values.AddOrUpdate(key, jValue, (_, _) => jValue);
        RequestSave();
    }

    /// <inheritdoc />
    protected override void InternalSafeRemove(string key)
    {
        if (_values.TryRemove(key, out _))
        {
            RequestSave();
        }
    }

    private void RequestSave()
    {
        Interlocked.Increment(ref _changeVersion);
        _onNeedToSave.OnNext(Unit.Default);
    }

    private void InternalSaveChanges(Unit unit)
    {
        using (_sync.EnterScope())
        {
            SavePendingChanges(throwOnError: !_deferredFlush);
        }
    }

    /// <summary>
    /// Saves pending changes without waiting for the deferred save timer.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel before saving starts.</param>
    /// <returns>A task that completes after saving or reports the error.</returns>
    protected Task FlushPendingChangesAsync(CancellationToken cancellationToken)
    {
        return Task.Run(
            () =>
            {
                using (_sync.EnterScope())
                {
                    ThrowIfDisposed();
                    cancellationToken.ThrowIfCancellationRequested();
                    SavePendingChanges(throwOnError: true);
                }
            },
            cancellationToken
        );
    }

    private void SavePendingChanges(bool throwOnError)
    {
        var version = Volatile.Read(ref _changeVersion);
        if (version == _savedVersion)
        {
            return;
        }

        try
        {
            using (var stream = BeginSaveChanges())
            {
                using (
                    var file = new StreamWriter(
                        stream,
                        new UTF8Encoding(false),
                        1024,
                        leaveOpen: true
                    )
                )
                {
                    if (_sortKeysInFile)
                    {
                        _serializer.Serialize(file, new SortedDictionary<string, JToken>(_values));
                    }
                    else
                    {
                        _serializer.Serialize(file, _values);
                    }
                }

                switch (stream)
                {
                    case FileStream fileStream:
                        fileStream.Flush(flushToDisk: true);
                        break;
                    case FileSystemStream fileSystemStream:
                        fileSystemStream.Flush(flushToDisk: true);
                        break;
                }
            }

            EndSaveChanges();

            // A change made during the write is still pending.
            _savedVersion = version;
        }
        catch (Exception e)
        {
            var error = InternalPublishError(
                new ConfigurationException("Error to serialize configuration and save it", e)
            );
            if (throwOnError)
            {
                throw error;
            }
        }
    }

    /// <summary>
    /// Completes a save operation after the JSON payload has been written.
    /// </summary>
    protected abstract void EndSaveChanges();

    /// <summary>
    /// Begins a save operation and returns the destination stream.
    /// </summary>
    /// <returns>The stream used to write configuration data.</returns>
    protected abstract Stream BeginSaveChanges();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _onNeedToSave.Dispose();
            _saveSubscribe.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        await CastAndDispose(_onNeedToSave);
        await CastAndDispose(_saveSubscribe);

        await base.DisposeAsyncCore();

        return;

        static async ValueTask CastAndDispose(IDisposable resource)
        {
            if (resource is IAsyncDisposable resourceAsyncDisposable)
            {
                await resourceAsyncDisposable.DisposeAsync();
            }
            else
            {
                resource.Dispose();
            }
        }
    }
}
