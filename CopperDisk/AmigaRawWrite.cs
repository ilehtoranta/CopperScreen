/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CopperDisk;

internal static class AmigaRawWrite
{
    private const int SectorSize = AmigaHardfile.SectorSize;

    // On these Unix ABIs pwrite takes a 64-bit off_t.
    internal static bool IsSupported => OperatingSystem.IsWindows() ||
        (Environment.Is64BitProcess && (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()));

    // The owner supplies a synchronous, buffered file handle and an aligned,
    // validated span. Report only completed sectors to the guest.
    internal static bool TryWrite(SafeFileHandle handle, ReadOnlySpan<byte> source, long offset, out int completed)
    {
        var (written, failed) = WriteOnce(handle, source, offset);
        completed = written - written % SectorSize;
        if (written == source.Length) return !failed;
        if (failed && written != completed) return false;

        // A whole-range rejection (for example a locked sector late in the
        // range) can leave earlier sectors writable. Probe the remainder in
        // order, without rewriting bytes the bulk call reported as written.
        try
        {
            while (completed < source.Length)
            {
                var end = completed + SectorSize;
                RandomAccess.Write(handle, source[written..end], offset + written);
                completed = written = end;
            }
        }
        catch (IOException) { return false; }
        return true;
    }

    private static (int Written, bool Failed) WriteOnce(SafeFileHandle handle, ReadOnlySpan<byte> source, long offset)
    {
        ref var bytes = ref MemoryMarshal.GetReference(source);
        if (OperatingSystem.IsWindows())
        {
            // WriteFile can discard the completion byte count on errors.
            // NtWriteFile exposes the synchronous request's I/O status block.
            var completion = default(IoStatusBlock);
            var status = NtWriteFile(handle, 0, 0, 0, ref completion, in bytes, (uint)source.Length, in offset, 0);
            return (checked((int)completion.Information), status < 0);
        }

        // The synchronous hardfile owner keeps the descriptor open throughout
        // the call. POSIX reports any completed prefix as a nonnegative count.
        var count = PWrite(handle.DangerousGetHandle().ToInt32(), in bytes, (nuint)source.Length, offset);
        GC.KeepAlive(handle);
        return count < 0 ? (0, true) : ((int)count, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        private nint _status;
        internal nuint Information;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtWriteFile(SafeFileHandle file, nint completionEvent, nint apcRoutine, nint apcContext,
        ref IoStatusBlock completion, in byte buffer, uint length, in long offset, nint key);

    [DllImport("libc", EntryPoint = "pwrite")]
    private static extern nint PWrite(int file, in byte buffer, nuint length, long offset);
}
