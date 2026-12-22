namespace CopperScreen;

// Owned by the diagnostic field producer. The audio callback never reads input.
internal sealed class PalRefillGuard
{
    private int remaining, protectedFields, inputRefills;
    internal int ProtectedFields => Volatile.Read(ref protectedFields);
    internal int InputRefills => Volatile.Read(ref inputRefills);

    internal bool RefillNow(bool pendingInput)
    {
        if (remaining > 0) return true;
        if (!pendingInput) return false;
        inputRefills++;
        return true;
    }

    internal void BeforeSubmit(double workMs, bool lowReserve)
    {
        if (remaining > 0)
        {
            remaining--;
            protectedFields++;
        }
        // One half second of ordinary two-slot refill after a warning.
        if (workMs >= 12 || lowReserve) remaining = 25;
    }
}
