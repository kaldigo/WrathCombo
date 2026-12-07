namespace WrathCombo.Engine.Selection;

internal static class RdmMeleeSequence
{
    internal static uint Normalize(uint action) => action switch { 45960 => 7527, 45961 => 7528, 45962 => 7529, _ => action };

    // Follow the sequence already started, independently of the next ST/AoE input.
    internal static uint Next(uint previous, bool active, int stacks)
    {
        previous = Normalize(previous);
        if (active && previous is 7525 or 7526) return 16530; // Scorch
        if (active && previous == 16530) return 25858; // Resolution
        if (stacks == 3) return 7526; // Caller chooses Verholy/Verflare.
        if (!active) return 0;
        return previous switch
        {
            7504 or 7527 => 7512, // Zwerchhau
            7512 or 7528 => 7516, // Redoublement
            7513 when stacks > 0 => 7513, // Some native contexts report the base Moulinet ID.
            7530 or 37002 => 7513, // Native Moulinet adjustment selects Deux/Trois.
            _ => 0,
        };
    }
}
