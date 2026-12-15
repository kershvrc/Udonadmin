using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A rank-gated teleporter for doors, portals and buttons. Add one to each object that should teleport
/// players. Every teleporter has its own settings, so you can have a VIP door, a staff door, an owner-only
/// vault, a door that sends each rank somewhere different, and so on. Ranks come from UdonAdminSystem.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class UdonAdminTeleporter : UdonSharpBehaviour
{
    [Tooltip("The scene's UdonAdminSystem object")]
    public UdonAdminSystem system;

    [Header("Who can use it")]
    [Tooltip("Minimum rank: 0 = everyone, 1 = VIP, 2 = Mod, 3 = Admin, 4 = Owner")]
    [Range(0, 4)] public int minTier = 1;

    [Header("Where it goes")]
    [Tooltip("Default destination (any empty GameObject placed where you want players to land)")]
    public Transform destination;
    [Tooltip("Optional per-rank destinations. Index 0 = no rank, 1 = VIP, 2 = Mod, 3 = Admin, 4 = Owner. A rank with an entry goes there instead of the default destination.")]
    public Transform[] rankDestinations;

    [Header("Behaviour")]
    [Tooltip("On: walking into this object's trigger collider teleports you. Off: you have to interact with it (click).")]
    public bool teleportOnTriggerEnter = false;
    [Tooltip("Shown to players who don't have the rank")]
    public string deniedMessage = "Access denied";

    public override void Interact()
    {
        TryTeleport();
    }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (teleportOnTriggerEnter && Utilities.IsValid(player) && player.isLocal) TryTeleport();
    }

    void TryTeleport()
    {
        if (system == null) return;

        // frozen or jailed players can't use teleporters
        if (system.LocalIsRestricted())
        {
            system.ShowLocalBanner("You can't use that right now");
            return;
        }

        int tier = system.LocalTier();
        if (tier < minTier)
        {
            system.ShowLocalBanner(deniedMessage);
            return;
        }

        Transform dest = destination;
        if (rankDestinations != null && tier >= 0 && tier < rankDestinations.Length && rankDestinations[tier] != null)
            dest = rankDestinations[tier];

        if (dest == null)
        {
            system.ShowLocalBanner("This teleporter has no destination");
            return;
        }

        Networking.LocalPlayer.TeleportTo(dest.position, dest.rotation);
    }
}
