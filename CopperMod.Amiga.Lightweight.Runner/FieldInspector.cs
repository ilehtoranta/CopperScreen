// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Text.Json;
using System.Text.Json.Serialization;
using CopperMod.Amiga.Lightweight;

internal static class FieldInspector
{
    // One entry per accepted slot, including long programmable lines. A full
    // ring cannot prove that the beginning of a field is still present.
    public const int Capacity = 131072;

    public static void Save(LightweightDebugger debugger, int field, string path)
    {
        var dma = debugger.RecentTransfers(Capacity);
        var copper = debugger.RecentCopper(Capacity);
        if (dma.Length == Capacity || copper.Length == Capacity)
            throw new InvalidOperationException("The field exceeds the diagnostic trace capacity.");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, new
        {
            Field = field,
            End = debugger.Beam,
            Chipset = debugger.InspectChipset(),
            Copper = copper,
            Transfers = dma
        }, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } });
    }
}
