// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Copper68k;
using CopperDisk;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightHdfBus
{
    internal static void TransferDisk(LightweightStatePort p, AmigaHardfile disk)
    {
        p.Match(disk.Unit, "hardfile unit");
        p.Match(disk.ReadOnly, "hardfile write access");
        p.Match(disk.MountMode, "hardfile mount mode");
        p.Match(disk.ExposeBootNode, "hardfile boot mode");
        p.Match(disk.StateBaseDirectory is not null, "hardfile base policy");
        p.Identity(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(disk.Partition))), "partition");
        var identity = p.Loading ? new byte[SHA256.HashSizeInBytes] : disk.BaseDigest();
        p.Block(identity);
        if (p.Loading)
        {
            if (disk.StateBaseDirectory is not null) disk.SelectGeneratedBase(identity);
            LightweightStatePort.Check(disk.BaseDigest().AsSpan().SequenceEqual(identity),
                $"Base image {Path.GetFileName(disk.Path)} has changed.");
        }
        p.Match(disk.SectorCount, "hardfile size");
        if (!p.Loading)
        {
            var sectors = disk.ChangedSectors.Order().ToArray();
            p.Count(sectors.Length, MaxChangedSectors);
            var buffer = new byte[AmigaHardfile.SectorSize];
            foreach (var sector in sectors)
            {
                p.Value(sector);
                disk.Read(sector * AmigaHardfile.SectorSize, buffer);
                p.Block(buffer);
            }
            p.AfterWrite(() => disk.ProtectBase(identity));
            return;
        }
        var count = p.Count(0, MaxChangedSectors);
        LightweightStatePort.Check(count <= disk.SectorCount);
        disk.ForkSnapshot();
        for (var i = 0; i < count; i++)
        {
            var sector = p.Value(0L);
            var data = new byte[AmigaHardfile.SectorSize];
            p.Block(data);
            disk.LoadChangedSector(sector, data);
        }
    }

    internal const int MaxChangedSectors = 1 << 20;

    internal void Transfer(LightweightStatePort p)
    {
        CopperHdf.Transfer(p);
        p.Match(HostFs is not null, "shared volumes");
        HostFs?.Transfer(p);
        // Construction reinstalled all relocatable ROM gateways. Rebind the
        // variable-address guest resident handlers without rewriting guest RAM.
        if (!p.Loading)
        {
            p.Count(_fixedGateways.Count, 7);
            foreach (var (address, token) in _fixedGateways.OrderBy(pair => pair.Value))
            {
                p.Value(address);
                p.Value(token);
            }
            return;
        }
        var count = p.Count(0, 7);
        for (var i = 0; i < count; i++)
        {
            var address = p.Value(0u);
            var token = p.Value(0u);
            var callback = CopperHdf.DeviceHandler(address) ?? HostFs?.PacketHandler(address);
            if (callback is null || token != _nextToken + 1 || !_fixedGateways.TryAdd(address, token))
                throw new InvalidDataException("Invalid guest device gateway.");
            RegisterRelocatableHostGateway(callback);
        }
    }
}

internal sealed partial class CopperHdfController
{
    private void TransferDetached(LightweightStatePort p)
    {
        // Only a digest of a previously selected path crosses the wire.
        // Reopening a medium still requires the caller to supply it and
        // match its base image, size and generated-disk policy.
        var count = p.Count(_detached?.Count ?? 0, 4096);
        if (!p.Loading)
        {
            foreach (var (key, disk) in _detached!.OrderBy(d => d.Key, StringComparer.Ordinal))
            {
                p.Block(Convert.FromHexString(key));
                p.Block(disk.Digest);
                p.Value(disk.Capacity);
                p.Value(disk.Generated);
                p.Count(disk.Changes.Count, LightweightHdfBus.MaxChangedSectors);
                foreach (var (sector, data) in disk.Changes.OrderBy(s => s.Key))
                {
                    p.Value(sector);
                    p.Block(data);
                }
            }
            return;
        }

        _detached = new();
        for (var i = 0; i < count; i++)
        {
            var key = new byte[SHA256.HashSizeInBytes];
            var digest = new byte[SHA256.HashSizeInBytes];
            p.Block(key);
            p.Block(digest);
            var capacity = p.Value(0L);
            var generated = p.Value(false);
            var changes = p.Count(0, LightweightHdfBus.MaxChangedSectors);
            LightweightStatePort.Check(capacity >= changes && capacity <= long.MaxValue / AmigaHardfile.SectorSize);
            var disk = new AmigaHardfile.DetachedDisk(digest, capacity, generated, new());
            LightweightStatePort.Check(_detached.TryAdd(Convert.ToHexString(key), disk));
            for (var j = 0; j < changes; j++)
            {
                var sector = p.Value(0L);
                var data = new byte[AmigaHardfile.SectorSize];
                p.Block(data);
                LightweightStatePort.Check((ulong)sector < (ulong)capacity && disk.Changes.TryAdd(sector, data));
            }
        }
    }

    internal Action<M68kCpuState>? DeviceHandler(uint address) =>
        _deviceBase == 0 ? null : (_deviceBase - address) switch
        {
            6 => HostDeviceOpen, 12 => HostDeviceClose, 18 => HostDeviceExpunge,
            24 => HostDeviceExtFunc, 30 => HostDeviceBeginIo, 36 => HostDeviceAbortIo, _ => null
        };

    internal void Transfer(LightweightStatePort p)
    {
        TransferBoard(p);
        // An optional negative tag cannot be mistaken for an ordinary drive
        // count by earlier readers. A machine without swaps keeps its layout.
        var drives = p.Value(_detached?.Count > 0 ? -1 : _hardfiles.Count);
        if (drives == -1)
        {
            TransferDetached(p);
            drives = p.Value(_hardfiles.Count);
        }
        LightweightStatePort.Check(drives == _hardfiles.Count, "Save state hardfiles mismatch.");
        foreach (var disk in _hardfiles.OrderBy(pair => pair.Key))
            LightweightHdfBus.TransferDisk(p, disk.Value);

        _bootstrapInstalled = p.Value(_bootstrapInstalled);
        _diagCopyBase = p.Value(_diagCopyBase);
        _execBase = p.Value(_execBase);
        _expansionBase = p.Value(_expansionBase);
        _configDev = p.Value(_configDev);
        _deviceBase = p.Value(_deviceBase);
        DiagBootstrapCalled = p.Value(DiagBootstrapCalled);
        BootBootstrapCalled = p.Value(BootBootstrapCalled);
        ResidentInitCalled = p.Value(ResidentInitCalled);
        DeviceRegistered = p.Value(DeviceRegistered);
        BootNodeRegistered = p.Value(BootNodeRegistered);
        BootNodeAddress = p.Value(BootNodeAddress);
        DeviceNodeAddress = p.Value(DeviceNodeAddress);

        TransferUnitMap(_unitAddresses);
        TransferUnitMap(_changeCounts);
        TransferSet(_changeInterruptRequests);
        TransferSet(_ejectedUnits);
        _completionLatch = p.Value(_completionLatch);
        _timedInterruptInstalled = p.Value(_timedInterruptInstalled);
        p.Match(_timedUnits.Length, "timed drives");
        foreach (var unit in _timedUnits)
        {
            p.Match(unit.Number);
            unit.Drive.Transfer(p);
            for (var i = 0; i < unit.Queue.Length; i++) unit.Queue[i] = Request(unit.Queue[i]);
            p.Block(unit.Staging);
            unit.Active = Request(unit.Active);
            unit.Head = p.Count(unit.Head, unit.Queue.Length - 1);
            unit.Count = p.Count(unit.Count, unit.Queue.Length);
            unit.Outstanding = p.Count(unit.Outstanding, unit.Queue.Length);
            unit.Completed = p.Value(unit.Completed);
            unit.Copied = p.Value(unit.Copied);
            unit.Running = p.Value(unit.Running);
            unit.WaitingSector = p.Value(unit.WaitingSector);
            unit.PhaseCycle = p.Value(unit.PhaseCycle);
            unit.Phase = p.Value(unit.Phase);
        }
        _readyHead = p.Count(_readyHead, Math.Max(0, _readyRequests.Length - 1));
        _readyCount = p.Count(_readyCount, _readyRequests.Length);
        for (var i = 0; i < _readyCount; i++)
        {
            var index = (_readyHead + i) % _readyRequests.Length;
            var ready = _readyRequests[index];
            var address = p.Value(ready.Address);
            var unit = p.Count(p.Loading ? 0 : Array.IndexOf(_timedUnits, ready.Unit), _timedUnits.Length - 1);
            if (p.Loading) _readyRequests[index] = new(address, _timedUnits[unit]);
        }

        TimedRequest Request(TimedRequest request) =>
            new(p.Value(request.Address), p.Value(request.Destination), p.Value(request.Sector), p.Value(request.Bytes));

        void TransferUnitMap(Dictionary<int, uint> entries)
        {
            var count = p.Count(entries.Count, 65536);
            if (p.Loading)
            {
                entries.Clear();
                for (var i = 0; i < count; i++) entries.Add(p.Value(0), p.Value(0u));
            }
            else foreach (var (key, value) in entries) { p.Value(key); p.Value(value); }
        }

        void TransferSet<T>(HashSet<T> entries) where T : unmanaged
        {
            var count = p.Count(entries.Count, 65536);
            if (p.Loading)
            {
                entries.Clear();
                for (var i = 0; i < count; i++) LightweightStatePort.Check(entries.Add(p.Value(default(T))));
            }
            else foreach (var value in entries) p.Value(value);
        }
    }
}

internal sealed partial class LightweightHostFsController
{
    internal Action<M68kCpuState>? PacketHandler(uint address) =>
        _copy != 0 && address == _copy + PacketGatewayOffset ? Packet : null;
}
