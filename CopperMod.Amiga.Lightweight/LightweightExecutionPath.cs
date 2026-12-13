// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

// Immutable fitted traits specialize shared CCK code. Live register controls
// remain device state and take effect at their existing input/output phases.
internal interface ILightweightExecutionPath
{
    static abstract bool EnhancedDisplay { get; }
    static abstract bool Aga { get; }
    static abstract bool Fmv { get; }
    static abstract bool Trace { get; }
}

internal readonly struct OcsExecutionPath : ILightweightExecutionPath
{
    public static bool Fmv => false;
    public static bool Trace => false;
    public static bool EnhancedDisplay => false;
    public static bool Aga => false;
}

internal readonly struct EcsExecutionPath : ILightweightExecutionPath
{
    public static bool Fmv => false;
    public static bool Trace => false;
    public static bool EnhancedDisplay => true;
    public static bool Aga => false;
}

internal readonly struct AgaExecutionPath : ILightweightExecutionPath
{
    public static bool Fmv => false;
    public static bool Trace => false;
    public static bool EnhancedDisplay => true;
    public static bool Aga => true;
}

internal readonly struct FmvExecutionPath : ILightweightExecutionPath
{
    public static bool Fmv => true;
    public static bool Trace => false;
    public static bool EnhancedDisplay => true;
    public static bool Aga => true;
}

// Only selected while an inspector is recording. The JIT eliminates Trace
// branches entirely from normal execution.
internal readonly struct InspectorExecutionPath<T> : ILightweightExecutionPath where T : struct, ILightweightExecutionPath
{
    public static bool Fmv => T.Fmv;
    public static bool Trace => true;
    public static bool EnhancedDisplay => T.EnhancedDisplay;
    public static bool Aga => T.Aga;
}
