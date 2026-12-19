using CopperDisk;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    internal bool LongplayHasPrivateMedia => _configuration.HostDirectories.Count != 0 ||
        _hdf?.CopperHdf.Hardfiles.Count > 0 || _a1200Io?.IdeMedia is not null;

    // Must run on the source machine's owner. Only the candidate, with
    // independent read-only base handles, may outlive that owner boundary.
    internal LightweightA500Machine CreateLongplayStorageCandidate(Stream state, string directory, bool resume,
        CancellationToken token)
    {
        if (!LongplayHasPrivateMedia) throw new InvalidOperationException("No hardfile media to isolate.");
        if (!resume) Directory.CreateDirectory(directory);
        else if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("The private longplay media folder is missing.");
        NoLinks(directory);
        var hardfiles = _hdf?.CopperHdf.Hardfiles.Values
            .Select(d => d.MakeLongplayBase(directory, $"unit-{d.Unit}", resume, token)).ToArray() ?? [];
        var ide = _a1200Io?.IdeMedia;
        var ideMaster = ide == null ? null : _configuration.IdeMaster! with
        { Media = ide.MakeLongplayBase(directory, "ide", resume, token) };

        var shared = new List<LightweightHostDirectoryConfiguration>();
        for (int i = 0; i < _configuration.HostDirectories.Count; i++)
        {
            var volume = _configuration.HostDirectories[i];
            string target = Path.Combine(directory, $"volume-{i}");
            if (!resume)
            {
                if (volume.SnapshotOnRestore) Directory.CreateDirectory(target);
                else CopyReadOnlyVolume(volume.Path, target, token);
            }
            NoLinks(target);
            shared.Add(volume with { Path = target });
        }
        token.ThrowIfCancellationRequested();
        return CreateStateCandidate(state, out _, default, null, _configuration with
        {
            Hardfiles = hardfiles, IdeMaster = ideMaster, HostDirectories = shared, StorageObserver = null
        });
    }

    private static void CopyReadOnlyVolume(string source, string destination, CancellationToken token)
    {
        long remaining = 1L << 30;
        int entries = 0;
        Copy(source, destination, 0);
        void Copy(string from, string to, int depth)
        {
            if (depth > 64) throw new InvalidDataException("WHDLoad game folder nesting exceeds the longplay limit.");
            token.ThrowIfCancellationRequested();
            NoLinks(from);
            Directory.CreateDirectory(to);
            foreach (string input in Directory.EnumerateFileSystemEntries(from))
            {
                token.ThrowIfCancellationRequested();
                if (++entries > 100_000) throw new InvalidDataException("WHDLoad game folder exceeds the longplay file limit.");
                NoLinks(input);
                string output = Path.Combine(to, Path.GetFileName(input));
                if (Directory.Exists(input)) Copy(input, output, depth + 1);
                else
                {
                    if ((remaining -= new FileInfo(input).Length) < 0)
                        throw new InvalidDataException("WHDLoad game folder exceeds the 1 GiB longplay copy limit.");
                    File.Copy(input, output, overwrite: false);
                    File.SetLastWriteTimeUtc(output, File.GetLastWriteTimeUtc(input));
                }
            }
            Directory.SetLastWriteTimeUtc(to, Directory.GetLastWriteTimeUtc(from));
        }
    }

    private static void NoLinks(string path)
    {
        for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
            if (Path.Exists(p) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Longplay media cannot use linked directories or files.");
    }
}
