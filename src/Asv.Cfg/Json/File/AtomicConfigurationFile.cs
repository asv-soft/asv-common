using System;
using System.ComponentModel;
using System.IO;
using System.IO.Abstractions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Asv.Cfg;

internal static class AtomicConfigurationFile
{
    private const int LinuxCloseOnExec = 0x80000;
    private const int MoveFileReplaceExisting = 0x1;
    private const int MoveFileWriteThrough = 0x8;

    public static void Copy(IFileSystem fileSystem, string source, string destination)
    {
        Write(
            fileSystem,
            destination,
            output =>
            {
                using var input = fileSystem.File.OpenRead(source);
                input.CopyTo(output);
            }
        );
    }

    public static void Write(IFileSystem fileSystem, string destination, Action<Stream> write)
    {
        var directory =
            fileSystem.Path.GetDirectoryName(destination)
            ?? throw new IOException("The configuration file has no parent directory.");
        var temporaryFile = fileSystem.Path.Combine(directory, $".asv-cfg-{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
        };
        var physicalFileSystem = fileSystem is FileSystem;
        if (physicalFileSystem && OperatingSystem.IsLinux() && fileSystem.File.Exists(destination))
        {
            options.UnixCreateMode = fileSystem.File.GetUnixFileMode(destination);
        }

        var temporaryFileCreated = false;
        try
        {
            using (var stream = fileSystem.File.Open(temporaryFile, options))
            {
                temporaryFileCreated = true;
                write(stream);
                if (OperatingSystem.IsLinux() && options.UnixCreateMode is { } mode)
                {
                    fileSystem.File.SetUnixFileMode(temporaryFile, mode);
                }

                stream.Flush(flushToDisk: true);
            }

            if (physicalFileSystem && OperatingSystem.IsWindows())
            {
                ReplaceWindowsFile(temporaryFile, destination);
                return;
            }

            fileSystem.File.Move(temporaryFile, destination, overwrite: true);
            if (physicalFileSystem && OperatingSystem.IsLinux())
            {
                FlushLinuxDirectory(directory);
            }
        }
        catch
        {
            if (temporaryFileCreated)
            {
                try
                {
                    fileSystem.File.Delete(temporaryFile);
                }
                catch (Exception cleanupError)
                    when (cleanupError is IOException or UnauthorizedAccessException)
                {
                    // Preserve the original save error for the caller.
                }
            }

            throw;
        }
    }

    private static void ReplaceWindowsFile(string source, string destination)
    {
        var replaced = MoveFileExW(
            WindowsExtendedPath(source),
            WindowsExtendedPath(destination),
            MoveFileReplaceExisting | MoveFileWriteThrough
        );
        if (!replaced)
        {
            throw new IOException(
                $"Could not replace the configuration file '{destination}'.",
                new Win32Exception(Marshal.GetLastPInvokeError())
            );
        }
    }

    private static string WindowsExtendedPath(string path)
    {
        if (
            path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal)
        )
        {
            return path;
        }

        return path.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;
    }

    private static void FlushLinuxDirectory(string path)
    {
        var descriptor = Open(path, LinuxCloseOnExec);
        if (descriptor < 0)
        {
            throw new IOException(
                $"Could not open configuration directory '{path}' (errno {Marshal.GetLastPInvokeError()})."
            );
        }

        using var handle = new SafeFileHandle(descriptor, ownsHandle: true);
        if (Sync(handle) != 0)
        {
            throw new IOException(
                $"Could not flush configuration directory '{path}' (errno {Marshal.GetLastPInvokeError()})."
            );
        }
    }

    [DllImport(
        "kernel32.dll",
        CharSet = CharSet.Unicode,
        ExactSpelling = true,
        SetLastError = true
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string source, string destination, int flags);

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
    private static extern int Sync(SafeFileHandle handle);
}
