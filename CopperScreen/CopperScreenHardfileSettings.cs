
namespace CopperScreen;

internal sealed record CopperScreenHardfileSettings(
	int Unit,
	string Path,
	bool ReadOnly,
	long CreateSizeBytes,
	AmigaHardfileMountMode Mode = AmigaHardfileMountMode.Auto,
	AmigaHardfilePartitionMetadata? Partition = null,
    bool? SparseStorage = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? StateBaseDirectory { get; init; }

    internal static CopperScreenHardfileSettings Ffs(int unit, string path, bool readOnly, string geometry)
    {
        var p = CopperDisk.AmigaFfsPartition.ParseGeometry(geometry);
        return new(unit, path, readOnly, 0, AmigaHardfileMountMode.Partition, new()
        {
            DeviceName = p.DeviceName, TableSize = p.TableSize, DosType = p.DosType,
            SizeBlockLongs = p.SizeBlockLongs, SectorsPerBlock = p.SectorsPerBlock,
            Surfaces = p.Surfaces, BlocksPerTrack = p.BlocksPerTrack,
            LowCylinder = p.LowCylinder, HighCylinder = p.HighCylinder,
            ReservedBlocks = p.ReservedBlocks, MaxTransfer = p.MaxTransfer, Mask = p.Mask,
        });
    }

    internal void ValidateCopperStart(bool checkImage, bool fullFileSystems = false)
    {
        if (Unit != 0 || Mode is not (AmigaHardfileMountMode.Partition or AmigaHardfileMountMode.RigidDiskBlock) || CreateSizeBytes != 0)
            throw new NotSupportedException("CopperStart supports one existing hard disk image on unit 0. Select RDB for partitions stored in the image, or Partition for explicit filesystem geometry. Image creation and automatic layout detection are not supported.");
        if (Mode == AmigaHardfileMountMode.RigidDiskBlock)
        {
            if (checkImage) CopperDisk.AmigaRdbImage.Validate(Path);
            return;
        }
        var partition = CopperScreenLightweightSession.ConvertPartition(Partition);
        var (start, length) = fullFileSystems
            ? CopperDisk.AmigaFileSystemPartition.GetByteRange(partition)
            : CopperDisk.AmigaFfsPartition.GetByteRange(partition);
        if (checkImage)
        {
            if (!File.Exists(Path)) throw new FileNotFoundException("Choose an existing hard disk image.", Path);
            using var source = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var (capacity, _) = CopperDisk.AmigaHardfileImage.Inspect(source);
            if (capacity % 512 != 0 || capacity < start + length)
                throw new InvalidOperationException("The hard disk image must contain the entire configured partition and have a size divisible by 512 bytes.");
        }
    }
}
