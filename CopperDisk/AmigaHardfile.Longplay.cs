using System.Security.Cryptography;

namespace CopperDisk;

internal sealed partial class AmigaHardfile
{
    private bool _isolatedBase;

    internal AmigaHardfileConfiguration MakeLongplayBase(string directory, string name, bool resume,
        CancellationToken token)
    {
        if (_ioHook is not null || _backing.Vhd is not null)
            throw new NotSupportedException("Longplay currently isolates raw HDF images, not VHD or external storage hooks.");
        string path = System.IO.Path.Combine(directory, name + ".hdf");
        string? bases = StateBaseDirectory == null ? null : System.IO.Path.Combine(directory, name + "-bases");
        if (!resume)
        {
            var physical = _archivedBase ?? this;
            var input = physical._stream;
            if (input.Length > 8L * 1024 * 1024 * 1024)
                throw new NotSupportedException("A private longplay HDF is limited to 8 GiB per disk.");
            physical.Flush();
            long position = input.Position;
            try
            {
                input.Position = 0;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[1024 * 1024];
                    int copied;
                    while ((copied = input.Read(buffer)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, copied);
                        if (bases != null) hash.AppendData(buffer, 0, copied);
                    }
                    output.Flush(flushToDisk: true);
                }
                if (bases != null)
                {
                    Directory.CreateDirectory(bases);
                    File.Copy(path, System.IO.Path.Combine(bases, Convert.ToHexString(hash.GetHashAndReset()) + ".hdf"),
                        overwrite: false);
                }
            }
            finally { input.Position = position; }
        }
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            (bases != null && (File.GetAttributes(bases) & FileAttributes.ReparsePoint) != 0))
            throw new IOException("The private hardfile base cannot be a linked file or folder.");
        return new(Unit, path, ReadOnly, mountMode: MountMode, partition: Partition)
        {
            ExposeBootNode = ExposeBootNode, SparseStorage = false, StateBaseDirectory = bases, IsolatedBase = true
        };
    }
}
