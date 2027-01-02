using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Kurz.Compiler.Build;

/// <summary>A place could not be made: the system's message.</summary>
public sealed class PlaceException(string message) : Exception(message);

/// <summary> The places of <c>kurz run</c> and <c>kurz exec</c> (design record, section 2): a directory of its own per run,
/// under the directory <c>kurz</c> in the user's cache directory, as Rust's <c>dirs</c> crate names it, made readable, writable
/// and searchable by the user alone on Linux. A place holds a lock file, which the command that made it holds the operating
/// system's lock on, <c>flock</c>'s on Linux and <c>LockFileEx</c>'s on Windows, with a mark written into it before anything
/// else is written to the place, and opened so that no child inherits it. A start removes every place whose lock it can take
/// and whose lock file holds the mark, and leaves a place whose lock file is missing or empty alone; a removal takes the other
/// files and directories first and the lock file last, and one that fails is passed over without a word.
/// </summary>
public sealed class Place : IDisposable
{
    /// <summary>What every place's name starts with; a start reads no other directory of the command's.</summary>
    public const string Prefix = "place-";

    /// <summary>The name of the lock file in a place.</summary>
    public const string LockName = "lock";

    /// <summary>The mark a lock file holds once its place is the command's.</summary>
    public const string Mark = "kurz place 1\n";

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly SafeFileHandle lockFile;

    private Place(string directory, SafeFileHandle lockFile)
    {
        Directory = directory;
        this.lockFile = lockFile;
    }

    /// <summary>The place's directory.</summary>
    public string Directory { get; }

    /// <summary>
    /// The directory of the places, <c>kurz</c> under the user's cache directory: on Linux the one <c>XDG_CACHE_HOME</c> names where
    /// it is an absolute path, else <c>.cache</c> under the home directory, <c>HOME</c> or the user database's entry, which .NET's
    /// folder of the user's profile reads in that order; on Windows the known folder LocalAppData. Each is taken as the system names
    /// it, whether or not it is there, as <c>dirs</c> takes it: .NET's folders, asked without <c>DoNotVerify</c>, give an empty path
    /// for one that is not there. Null where there is none.
    /// </summary>
    public static string? Root() => Root(
        OperatingSystem.IsWindows(),
        Environment.GetEnvironmentVariable("XDG_CACHE_HOME"),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));

    /// <summary>As above, from what the system gave: the variable, the home directory and the known folder, the last two empty where there is none.</summary>
    internal static string? Root(bool windows, string? cacheHome, string home, string localAppData)
    {
        if (windows)
        {
            return localAppData.Length > 0 ? Path.Combine(localAppData, "kurz") : null;
        }

        if (!string.IsNullOrEmpty(cacheHome) && Path.IsPathFullyQualified(cacheHome))
        {
            return Path.Combine(cacheHome, "kurz");
        }

        return home.Length > 0 ? Path.Combine(home, ".cache", "kurz") : null;
    }

    /// <summary>Makes a place of its own under <paramref name="root"/>: its directory, its lock file, the lock, which this call waits for, and the mark.</summary>
    public static Place Make(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var directory = Path.Combine(root, Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
        try
        {
            if (OperatingSystem.IsWindows())
            {
                System.IO.Directory.CreateDirectory(root);
                System.IO.Directory.CreateDirectory(directory);
            }
            else
            {
                System.IO.Directory.CreateDirectory(root, OwnerOnly);
                System.IO.Directory.CreateDirectory(directory, OwnerOnly);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PlaceException(e.Message);
        }

        SafeFileHandle? lockFile = null;
        try
        {
            lockFile = Open(Path.Combine(directory, LockName), create: true);
            Lock(lockFile, wait: true);
            RandomAccess.Write(lockFile, System.Text.Encoding.UTF8.GetBytes(Mark), 0);
            return new Place(directory, lockFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            lockFile?.Dispose();
            Remove(directory);
            throw new PlaceException(e.Message);
        }
    }

    /// <summary>
    /// Removes every place under <paramref name="root"/> whose lock this call can take and whose lock file holds the mark: the places a
    /// run cut short left. A link among them is passed over, never followed.
    /// </summary>
    public static void RemoveLeft(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        IEnumerable<string> places;
        try
        {
            places = System.IO.Directory.EnumerateDirectories(root, Prefix + "*").ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var place in places)
        {
            bool left;
            try
            {
                if (File.GetAttributes(place).HasFlag(FileAttributes.ReparsePoint))
                {
                    continue; // no command made a link, and a removal through it would empty the directory it names
                }

                using var lockFile = Open(Path.Combine(place, LockName), create: false);
                left = Lock(lockFile, wait: false) && Marked(lockFile);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
            {
                continue; // a lock file that is missing or cannot be opened: a command is making the place, or a run was cut short before its lock file
            }

            if (left)
            {
                Remove(place);
            }
        }
    }

    /// <summary>Closes the lock file, which lets the lock go, and removes the place.</summary>
    public void Dispose()
    {
        lockFile.Dispose();
        Remove(Directory);
    }

    /// <summary>Whether the lock file holds the mark and nothing else.</summary>
    private static bool Marked(SafeFileHandle lockFile)
    {
        var expected = System.Text.Encoding.UTF8.GetBytes(Mark);
        var buffer = new byte[expected.Length + 1];
        var read = RandomAccess.Read(lockFile, buffer, 0);
        return buffer.AsSpan(0, read).SequenceEqual(expected);
    }

    /// <summary>
    /// Removes the place, its other files and directories first and its lock file last; a removal that fails ends it without a word.
    /// On Linux the names are read and removed as the bytes the system holds: a name that is no UTF-8 text, which a program may
    /// give a file, reaches .NET as other characters than its own, and .NET's removal then asks the system for a file that is not there.
    /// There the walk goes by descriptors, each directory opened in its parent's with <c>O_NOFOLLOW</c> and each name removed in the
    /// directory that holds it (<c>unlinkat</c>), so that a directory a program swaps for a link while the removal runs is never followed;
    /// <paramref name="opening"/> is called with each directory's name between its refused <c>unlink</c> and its open, a test's stand-in
    /// for such a program.
    /// </summary>
    internal static void Remove(string place, Action<string>? opening = null)
    {
        if (OperatingSystem.IsLinux() && Native.Walks) // the offset of a name in what readdir gives is 64-bit Linux's
        {
            var directory = Opened(Native.Here, Terminated(System.Text.Encoding.UTF8.GetBytes(place)));
            if (directory < 0)
            {
                return; // not there, or a link, which is never followed
            }

            try
            {
                var length = System.Text.Encoding.UTF8.GetByteCount(place);
                var lockName = System.Text.Encoding.UTF8.GetBytes(LockName);
                foreach (var name in Names(directory) ?? [])
                {
                    if (!name.AsSpan().SequenceEqual(lockName))
                    {
                        RemoveTree(directory, name, length, opening);
                    }
                }

                if (Names(directory) is { } left && left.All(name => name.AsSpan().SequenceEqual(lockName))) // a place that cannot be read keeps its lock file
                {
                    _ = Native.UnlinkAt(directory, Terminated(lockName), 0); // last, and only once nothing else is left: a start finds a place by its lock file
                    _ = Native.RemoveDirectory(Terminated(System.Text.Encoding.UTF8.GetBytes(place)));
                }
            }
            finally
            {
                _ = Native.Close(directory);
            }

            return;
        }

        try
        {
            var gone = true;
            foreach (var entry in System.IO.Directory.EnumerateFileSystemEntries(place).ToList())
            {
                gone &= Path.GetFileName(entry) == LockName || Gone(entry);
            }

            if (gone)
            {
                File.Delete(Path.Combine(place, LockName));
                System.IO.Directory.Delete(place);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // without a word: a start removes a place left with its marked lock file
        }
    }

    /// <summary>
    /// Removes an entry of a place on Windows, a directory with what is in it, and says whether it is gone: what the system still holds stays, and the
    /// rest goes. Windows refuses to remove what has the read-only attribute, which a copy of <c>--mutate</c> takes over from the program's file and a
    /// program can give one, so a refused entry loses it first (issue K1371). A link goes as itself, whose attributes are its own.
    /// </summary>
    private static bool Gone(string entry)
    {
        try
        {
            var attributes = File.GetAttributes(entry);
            var directory = attributes.HasFlag(FileAttributes.Directory);
            if (directory && !attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (var inside in System.IO.Directory.EnumerateFileSystemEntries(entry).ToList())
                {
                    _ = Gone(inside);
                }
            }

            Action<string> remove = directory ? System.IO.Directory.Delete : File.Delete;
            try
            {
                remove(entry);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attributes.HasFlag(FileAttributes.ReadOnly))
            {
                File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                remove(entry);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Removes what <paramref name="name"/> names in the directory open as <paramref name="parent"/>, whose path has
    /// <paramref name="length"/> bytes: a file, a link, which is never followed, or a directory with everything in it, each by the bytes of
    /// its name. The directory is opened in its parent with <c>O_NOFOLLOW</c>, so that a link put in its place after the refused
    /// <c>unlink</c> is left and not followed. A path of 4096 bytes or more is left, as the system's calls on a whole path leave it, which
    /// bounds the walk's depth.
    /// </summary>
    private static void RemoveTree(int parent, byte[] name, int length, Action<string>? opening)
    {
        length += 1 + name.Length; // the `/` before the name
        var terminated = Terminated(name);
        if (length >= Native.PathMax || Native.UnlinkAt(parent, terminated, 0) == 0 || Marshal.GetLastPInvokeError() != Native.IsDirectory)
        {
            return; // too long, removed, or not there, or not to be removed: a link went as a link, since unlinkat follows none
        }

        opening?.Invoke(System.Text.Encoding.UTF8.GetString(name));
        var directory = Opened(parent, terminated);
        if (directory < 0)
        {
            return; // a link put in its place since, never followed, or a directory that cannot be opened
        }

        try
        {
            foreach (var child in Names(directory) ?? [])
            {
                RemoveTree(directory, child, length, opening);
            }
        }
        finally
        {
            _ = Native.Close(directory);
        }

        _ = Native.UnlinkAt(parent, terminated, Native.RemoveDir);
    }

    /// <summary>
    /// Opens the directory <paramref name="name"/> names in the one open as <paramref name="parent"/>, whose permissions are its owner's alone from
    /// then on, since a program can leave one that lets nobody write, read or enter it, and the system then removes nothing in it (issue K1365).
    /// They change through a descriptor made with <c>O_PATH</c> and <c>O_NOFOLLOW</c>, which needs no permission of the directory, so that what a
    /// link names keeps its own. Without <c>/proc</c>, and where another user owns the directory, it is opened as it is. Below 0 where it cannot be.
    /// </summary>
    private static int Opened(int parent, byte[] name)
    {
        var there = Native.OpenAt(parent, name, Native.PathOnly | Native.DirectoryOnly | Native.NoFollow | Native.CloseOnExec, 0);
        if (there < 0)
        {
            return there;
        }

        try
        {
            _ = Native.ChangeMode(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/proc/self/fd/{there}"), (uint)OwnerOnly);
            return Native.OpenAt(there, Terminated("."u8.ToArray()), Native.DirectoryOnly | Native.CloseOnExec, 0);
        }
        finally
        {
            _ = Native.Close(there);
        }
    }

    /// <summary>
    /// The names in the directory open as <paramref name="directory"/>, each as the bytes the system holds, without <c>.</c> and
    /// <c>..</c>, read through a descriptor of its own, which starts at the first name; null where it cannot be read.
    /// </summary>
    private static List<byte[]>? Names(int directory)
    {
        var names = new List<byte[]>();
        var own = Native.OpenAt(directory, Terminated("."u8.ToArray()), Native.DirectoryOnly | Native.CloseOnExec, 0);
        if (own < 0)
        {
            return null;
        }

        var stream = Native.OpenDirectoryOf(own);
        if (stream == IntPtr.Zero)
        {
            _ = Native.Close(own);
            return null;
        }

        try
        {
            for (var entry = Native.ReadDirectory(stream); entry != IntPtr.Zero; entry = Native.ReadDirectory(stream))
            {
                var length = 0;
                while (Marshal.ReadByte(entry, Native.NameOffset + length) != 0)
                {
                    length++;
                }

                var name = new byte[length];
                Marshal.Copy(entry + Native.NameOffset, name, 0, length);
                if (!(length == 1 && name[0] == (byte)'.') && !(length == 2 && name[0] == (byte)'.' && name[1] == (byte)'.'))
                {
                    names.Add(name);
                }
            }
        }
        finally
        {
            _ = Native.CloseDirectory(stream); // and the descriptor, which the stream owns
        }

        return names;
    }

    private static byte[] Terminated(byte[] path) => [.. path, 0];

    /// <summary>
    /// Opens a lock file for reading and writing so that no child inherits it: on Linux through <c>open</c> with <c>O_CLOEXEC</c>, since
    /// .NET's own open takes a lock of its own that does not wait (knowledge/a-dotnet-open-takes-a-lock-that-does-not-wait.md); on Windows with delete sharing, so that another command's handle
    /// does not hold up a removal.
    /// </summary>
    private static SafeFileHandle Open(string path, bool create)
    {
        if (OperatingSystem.IsWindows())
        {
            return File.OpenHandle(path, create ? FileMode.CreateNew : FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        }

        var fd = Native.Open(path, Native.ReadWrite | Native.CloseOnExec | (create ? Native.Create | Native.Exclusive : 0), Convert.ToUInt32("600", 8));
        if (fd < 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new SafeFileHandle(fd, ownsHandle: true);
    }

    /// <summary>Takes the exclusive lock on the whole file, waiting for it or not; whether it was taken.</summary>
    private static bool Lock(SafeFileHandle file, bool wait)
    {
        if (OperatingSystem.IsWindows())
        {
            var overlapped = new NativeOverlapped { OffsetHigh = 0x40000000 }; // the byte 2^62, which a file's `Lock()` takes too (S32), as the compiler written in Kurz locks its places
            if (Native.LockFileEx(file, Native.ExclusiveLock | (wait ? 0 : Native.FailImmediately), 0, 1, 0, ref overlapped))
            {
                return true;
            }

            var error = Marshal.GetLastPInvokeError();
            if (!wait && error == Native.LockViolation)
            {
                return false;
            }

            throw new Win32Exception(error);
        }

        while (true)
        {
            if (Native.Flock(file, Native.LockExclusive | (wait ? 0 : Native.LockNonBlocking)) == 0)
            {
                return true;
            }

            var error = Marshal.GetLastPInvokeError();
            if (error == Native.Interrupted)
            {
                continue;
            }

            if (!wait && error == Native.WouldBlock)
            {
                return false;
            }

            throw new Win32Exception(error);
        }
    }

    /// <summary>The system calls of the lock and of the removal, as Linux on x86-64 and Windows number their flags, and Linux on 64-bit Arm where it numbers them apart.</summary>
    private static class Native
    {
        /// <summary>Whether the removal walks by descriptors: on the two systems whose numbers of <c>O_DIRECTORY</c> and <c>O_NOFOLLOW</c> this class holds.</summary>
        public static readonly bool Walks = RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;

        private static readonly bool Arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

        /// <summary><c>O_DIRECTORY</c>, with <c>O_RDONLY</c>, which is 0.</summary>
        public static readonly int DirectoryOnly = Arm ? 0x4000 : 0x10000;

        /// <summary><c>O_NOFOLLOW</c>.</summary>
        public static readonly int NoFollow = Arm ? 0x8000 : 0x20000;

        /// <summary><c>O_PATH</c>.</summary>
        public const int PathOnly = 0x200000;

        /// <summary><c>AT_FDCWD</c>, which a path from the root leaves unread.</summary>
        public const int Here = -100;

        /// <summary><c>AT_REMOVEDIR</c>.</summary>
        public const int RemoveDir = 0x200;

        /// <summary>The bytes of the longest path the system takes in one call, with its closing zero: <c>PATH_MAX</c>.</summary>
        public const int PathMax = 4096;

        public const int ReadWrite = 2;
        public const int Create = 0x40;
        public const int Exclusive = 0x80;
        public const int CloseOnExec = 0x80000;
        public const int LockExclusive = 2;
        public const int LockNonBlocking = 4;
        public const int Interrupted = 4;
        public const int WouldBlock = 11;
        public const int FailImmediately = 1;
        public const int ExclusiveLock = 2;
        public const int LockViolation = 33;
        public const int IsDirectory = 21;

        /// <summary>Where <c>d_name</c> stands in the <c>struct dirent</c> of 64-bit Linux, glibc's and musl's: after an inode number, an offset, a length and a type.</summary>
        public const int NameOffset = 19;

        [DllImport("libc", EntryPoint = "fdopendir", SetLastError = true)]
        public static extern IntPtr OpenDirectoryOf(int directory);

        [DllImport("libc", EntryPoint = "readdir", SetLastError = true)]
        public static extern IntPtr ReadDirectory(IntPtr stream);

        [DllImport("libc", EntryPoint = "closedir", SetLastError = true)]
        public static extern int CloseDirectory(IntPtr stream);

        [DllImport("libc", EntryPoint = "unlinkat", SetLastError = true)]
        public static extern int UnlinkAt(int directory, byte[] name, int flags);

        [DllImport("libc", EntryPoint = "rmdir", SetLastError = true)]
        public static extern int RemoveDirectory(byte[] path);

        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        public static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mode);

        [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
        public static extern int ChangeMode([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);

        [DllImport("libc", EntryPoint = "openat", SetLastError = true)]
        public static extern int OpenAt(int directory, byte[] name, int flags, uint mode);

        [DllImport("libc", EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int descriptor);

        [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
        public static extern int Flock(SafeFileHandle file, int operation);

        [DllImport("kernel32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool LockFileEx(SafeFileHandle file, int flags, int reserved, int lengthLow, int lengthHigh, ref NativeOverlapped overlapped);
    }
}
