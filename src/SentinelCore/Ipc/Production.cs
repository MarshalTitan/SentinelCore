namespace SentinelCore.Ipc;

/// <summary>In-process queries only. A missing provider or empty reply is unknown.</summary>
public static class Production
{
    // Query by item ID (uint -> bool). This endpoint cannot grant a purchase or travel permission.
    public const string VendorSearch = "Sentinel.SentinelExchange.OpenVendorResults.v1";
    public const string VendorOrder = "Sentinel.SentinelExchange.Order.v1";
    public static string DrawHub(string plugin) => $"Sentinel.{plugin}.DrawHub.v1";
    public const string HubState = "Sentinel.SentinelHub.Production.v1";
    public const string Stock = "Sentinel.SentinelInventory.Stock.v1";
    public const string InventoryLookup = "Sentinel.SentinelInventory.Lookup.v1";
    public const string RecipeLookup = "Sentinel.SentinelWorkshop.Lookup.v1";
    public const string GoalDraft = "Sentinel.SentinelGoals.TrackItem.v1";
    public const string AtlasLookup = "Sentinel.SentinelAtlas.Locate.v1";
    public const string SharedMissing = "Sentinel.SentinelDuo.SharedMissing.v1";

    public sealed record Readiness(bool RepairEnabled, int RepairThreshold, bool Busy, string Status);
    public sealed record Observation(string Location, int Count, long ObservedUnix);

    /// <summary>Old observations identify a place to look. Verify all counts before moving items.</summary>
    public static int Spendable(int verified, int reserved, int protectedCount) =>
        verified <= 0 || reserved < 0 || protectedCount < 0 ? 0 :
        (int)Math.Max(0L, (long)verified - reserved - protectedCount);

    /// <summary>The full reward must fit with no overflow or currency loss.</summary>
    public static bool CanReceive(long balance, long maximum, long reward) =>
        maximum > 0 && balance >= 0 && reward > 0 && balance <= maximum - reward;
}
