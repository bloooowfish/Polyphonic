using Dalamud.Game.ClientState.Keys;

namespace Polyphonic.Core;

/// <summary>
/// Tracks plugin-consumed keys whose raw Dalamud state was zeroed via SetRawValue
/// so held keys (modifiers, hammer-ons, piano keys) do not drop after one frame.
/// </summary>
public sealed class ConsumedKeyTracker
{
    private readonly HashSet<VirtualKey> consumedKeys = [];

    public int Count => this.consumedKeys.Count;

    public void MarkConsumed(VirtualKey vk)
    {
        if (vk != VirtualKey.NO_KEY)
            this.consumedKeys.Add(vk);
    }

    public void Clear() => this.consumedKeys.Clear();

    public void PruneReleased(Func<VirtualKey, bool> isPhysicalDown)
    {
        ArgumentNullException.ThrowIfNull(isPhysicalDown);
        if (this.consumedKeys.Count == 0)
            return;

        this.consumedKeys.RemoveWhere(vk => !isPhysicalDown(vk));
    }

    public bool IsDown(VirtualKey vk, bool rawDalamudDown, Func<VirtualKey, bool> isPhysicalDown)
    {
        ArgumentNullException.ThrowIfNull(isPhysicalDown);
        if (vk == VirtualKey.NO_KEY)
            return false;

        if (rawDalamudDown)
            return true;

        if (!this.consumedKeys.Contains(vk))
            return false;

        if (isPhysicalDown(vk))
            return true;

        this.consumedKeys.Remove(vk);
        return false;
    }
}
