using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZLogger;

namespace Asv.Cfg
{
    /// <summary>
    /// Stores all configuration values in a single JSON file.
    /// </summary>
    public class JsonOneFileConfiguration : JsonConfigurationBase
    {
        private readonly string _fileName;
        private readonly IFileSystem _fileSystem;
        private readonly string _backupFileName;

        /// <summary>
        /// Initializes a new instance of the <see cref="JsonOneFileConfiguration"/> class.
        /// </summary>
        /// <param name="fileName">The configuration file path.</param>
        /// <param name="createIfNotExist">A value indicating whether the file is created when missing.</param>
        /// <param name="flushToFileDelayMs">The optional delay used to defer saves.</param>
        /// <param name="sortKeysInFile">A value indicating whether keys are sorted when saved.</param>
        /// <param name="logger">The optional logger.</param>
        /// <param name="fileSystem">The optional file system abstraction.</param>
        /// <param name="timeProvider">The time provider used for deferred saves.</param>
        public JsonOneFileConfiguration(
            string fileName,
            bool createIfNotExist,
            TimeSpan? flushToFileDelayMs,
            bool sortKeysInFile = false,
            ILogger? logger = null,
            IFileSystem? fileSystem = null,
            TimeProvider? timeProvider = null
        )
            : base(
                () => LoadConfiguration(fileName, createIfNotExist, fileSystem, logger),
                flushToFileDelayMs,
                sortKeysInFile,
                timeProvider,
                logger
            )
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
            var fs = fileSystem ?? new FileSystem();
            var file = fs.Path.GetFullPath(fileName);
            _backupFileName = file + ".backup";

            _fileName = file;
            _fileSystem = fs;
        }

        private static Stream LoadConfiguration(
            string fileName,
            bool createIfNotExist,
            IFileSystem? fileSystem,
            ILogger? logger
        )
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

            var fs = fileSystem ?? new FileSystem();
            var file = fs.Path.GetFullPath(fileName);
            var backup = file + ".backup";
            logger ??= NullLogger.Instance;

            var dir = fs.Path.GetDirectoryName(file);
            ArgumentException.ThrowIfNullOrWhiteSpace(dir);

            if (fs.Directory.Exists(dir) == false)
            {
                if (!createIfNotExist)
                {
                    throw new DirectoryNotFoundException(
                        $"Directory with config file not exist: {dir}"
                    );
                }

                logger.ZLogWarning(
                    $"Directory with config file not exist. Try to create it: {dir}"
                );
                fs.Directory.CreateDirectory(dir);
            }

            if (fs.File.Exists(file))
            {
                if (IsValidJsonFile(fs, file) == false)
                {
                    logger.ZLogCritical($"Configuration file is corrupted: {file} => DELETE IT");
                    fs.File.Delete(file);
                }
            }
            if (fs.File.Exists(file) == false && fs.File.Exists(backup))
            {
                if (createIfNotExist == false)
                {
                    throw new ConfigurationException($"Configuration file not exist {file}");
                }

                if (IsValidJsonFile(fs, backup) == false)
                {
                    logger.ZLogCritical(
                        $"Configuration backup file is corrupted: {backup} => DELETE IT"
                    );
                    fs.File.Delete(backup);
                }
            }
            if (fs.File.Exists(file) == false && fs.File.Exists(backup))
            {
                logger.ZLogWarning(
                    $"Configuration file doesn't exist. Try to load from backup file: {backup} => {file}"
                );
                AtomicConfigurationFile.Copy(fs, backup, file);
            }

            if (fs.File.Exists(file) == false)
            {
                if (createIfNotExist)
                {
                    logger.ZLogWarning($"Config file not exist. Try to create {file}");
                    AtomicConfigurationFile.Write(fs, file, stream => stream.Write("{}"u8));
                }
                else
                {
                    throw new ConfigurationException($"Configuration file not exist {file}");
                }
            }

            return fs.File.OpenRead(file);
        }

        private static bool IsValidJsonFile(IFileSystem fileSystem, string fileName)
        {
            try
            {
                using var stream = fileSystem.File.OpenRead(fileName);
                using var streamReader = new StreamReader(stream);
                using var reader = new JsonTextReader(streamReader);
                JToken.ReadFrom(reader);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the configuration file path.
        /// </summary>
        public string FileName => _fileName;

        /// <summary>
        /// Saves pending changes without waiting for the deferred save timer.
        /// </summary>
        /// <remarks>
        /// The physical file is flushed before replacement. On Linux and Windows the
        /// replacement is also synchronized before saving completes.
        /// </remarks>
        /// <param name="cancellationToken">A token to cancel before saving starts.</param>
        /// <returns>A task that completes after the pending changes have been saved.</returns>
        /// <exception cref="ConfigurationException">The configuration could not be saved.</exception>
        public Task FlushAsync(CancellationToken cancellationToken = default) =>
            FlushPendingChangesAsync(cancellationToken);

        /// <inheritdoc />
        protected override void EndSaveChanges()
        {
            AtomicConfigurationFile.Copy(_fileSystem, _backupFileName, _fileName);
            Logger.ZLogTrace($"Flush configuration to file '{_fileName}' [{Count} items] ");
        }

        /// <inheritdoc />
        protected override Stream BeginSaveChanges()
        {
            if (_fileSystem.File.Exists(_backupFileName))
            {
                _fileSystem.File.Delete(_backupFileName);
            }

            return _fileSystem.File.Create(_backupFileName, 4096, FileOptions.WriteThrough);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"{nameof(JsonOneFileConfiguration)}[{_fileName}]";
        }

        /// <inheritdoc />
        protected override IEnumerable<string> InternalSafeGetReservedParts() => [];
    }
}
