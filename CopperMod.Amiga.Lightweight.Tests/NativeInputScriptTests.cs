using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class NativeInputScriptTests
{
    [Theory]
    [InlineData("adz", LightweightFloppyFormat.Adz)]
    [InlineData("dms", LightweightFloppyFormat.Dms)]
    [InlineData("adf", LightweightFloppyFormat.ExtendedAdf)]
    [InlineData("scp", LightweightFloppyFormat.Scp)]
    [InlineData("zip", LightweightFloppyFormat.Adz)]
    public void AdditionalMediaIsPreparedOnceAndMountedAtScriptedFrame(string extension, LightweightFloppyFormat format)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, $"[{{\"frame\":2,\"drive\":3,\"diskPath\":\"disk.{extension}\"}}]");
            var bytes = extension switch
            {
                "dms" => DiskFormatFixture.Dms(new byte[901120]),
                "adf" => DiskFormatFixture.Extended(new byte[901120]),
                "scp" => DiskFormatFixture.Scp(0, 80, 160),
                _ => DiskFormatFixture.Adz(new byte[901120])
            };
            var reads = 0; var script = new NativeInputScript(path, _ => { reads++; return bytes; }, 4);
            using var machine = new LightweightA500Machine(new() { FloppyDriveCount = 4 });
            script.Apply(machine, 0); Assert.False(machine.IsDriveMounted(3));
            script.Apply(machine, 2); Assert.Equal(format, machine.GetDriveFormat(3));
            Assert.True(machine.IsDriveWriteProtected(3)); Assert.Equal(1, reads);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false, "diskPath")]
    [InlineData(true, "diskPath")]
    [InlineData(false, "adfPath")]
    [InlineData(true, "adfPath")]
    public void ZipEntrySelectorSurvivesHostPathResolution(bool absolute, string property)
    {
        var path = Path.GetTempFileName();
        try
        {
            var archive = absolute ? Path.Combine(Path.GetDirectoryName(path)!, "Disk Set.zip") : "Disk Set.zip";
            const string selector = "#/Nested Directory/Disk 2.adf";
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new Dictionary<string, object> { ["frame"] = 2, [property] = archive + selector }
            }));
            var reads = 0;
            var script = new NativeInputScript(path, mediaPath =>
            {
                reads++;
                Assert.Equal(Path.GetFullPath(archive, Path.GetDirectoryName(path)!) + selector, mediaPath);
                return new byte[901120];
            });
            using var machine = new LightweightA500Machine();
            script.Apply(machine, 0);
            Assert.False(machine.IsAdfMounted);
            script.Apply(machine, 2);
            Assert.True(machine.IsAdfMounted);
            Assert.Equal(1, reads);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void MediaIsReadBeforeExecutionAndAppliedAtItsScriptedFrame(int delayFields)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                [{"frame":2,"adfPath":"second.adf"},{"frame":4,"ejectAdf":true}]
                """);
            var reads = 0;
            var script = new NativeInputScript(path, mediaPath =>
            {
                reads++;
                Assert.Equal(Path.Combine(Path.GetDirectoryName(path)!, "second.adf"), mediaPath);
                return new byte[80 * 2 * 11 * 512];
            }, delayFields: delayFields);
            Assert.Equal(1, reads);
            using var machine = new LightweightA500Machine();
            script.Apply(machine, 1 + delayFields);
            Assert.False(machine.IsAdfMounted);
            script.Apply(machine, 2 + delayFields);
            Assert.True(machine.IsAdfMounted);
            script.Apply(machine, 3 + delayFields);
            Assert.True(machine.IsAdfMounted);
            script.Apply(machine, 4 + delayFields);
            Assert.False(machine.IsAdfMounted);
            Assert.Equal(1, reads);
            Assert.False(script.ChangesMediaBetween(0, 2 + delayFields));
            Assert.True(script.ChangesMediaBetween(2 + delayFields, 3 + delayFields));
            Assert.True(script.ChangesMediaBetween(4 + delayFields, 5 + delayFields));
            Assert.False(script.ChangesMediaBetween(5 + delayFields, 10 + delayFields));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("[{\"frame\":0,\"adfPath\":\"disk.adf\",\"ejectAdf\":true}]")]
    [InlineData("[{\"frame\":0,\"adfPath\":\" \"}]")]
    [InlineData("[{\"frame\":2},{\"frame\":1}]")]
    [InlineData("[{\"frame\":0,\"drive\":-1,\"adfPath\":\"disk.adf\"}]")]
    [InlineData("[{\"frame\":0,\"drive\":1,\"adfPath\":\"disk.adf\"}]")]
    public void InvalidActionsAreRejectedBeforeMediaReads(string json)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json);
            Assert.Throws<ArgumentException>(() => new NativeInputScript(path,
                _ => throw new InvalidOperationException("Must not read media")));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ScriptedExternalDriveChangesDoNotEjectOtherMedia()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                [{"frame":0,"drive":1,"adfPath":"one.adf"},
                 {"frame":0,"drive":2,"adfPath":"two.adf"},
                 {"frame":0,"drive":3,"adfPath":"three.adf"},
                 {"frame":1,"drive":2,"ejectAdf":true}]
                """);
            var script = new NativeInputScript(path, _ => new byte[901120], driveCount: 4);
            using var m = new LightweightA500Machine(new() { FloppyDriveCount = 4 });
            m.MountAdf(new byte[901120]);
            script.Apply(m, 0);
            for (var i = 0; i < 4; i++) Assert.True(m.IsDriveMounted(i));
            script.Apply(m, 1);
            for (var i = 0; i < 4; i++) Assert.Equal(i != 2, m.IsDriveMounted(i));
        }
        finally { File.Delete(path); }
    }
}
