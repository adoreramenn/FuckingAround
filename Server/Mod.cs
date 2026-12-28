using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Serialization;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Services.InRaid;
using SPTarkov.Server.Core.Utils;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

namespace FuckingAround.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.ramen.fuckingaround";
    public string Name { get; init; } = "Fucking Around";
    public string Author { get; init; } = "ramen";
    public List<string>? Contributors { get; init; }
    public Version Version { get; init; } = new("1.0.0");
    public Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "GPL-3.0";
}

public record RaidRequest : IRequestData
{
    [JsonPropertyName("active")]
    public bool Active { get; set; }
}

/// <summary>Everyone who is in a raid that doesn't count.</summary>
public static class Raids
{
    public static readonly ConcurrentDictionary<MongoId, bool> Active = new();
}

/// <summary>The game says at the start of every raid if the box was checked, so an old answer never sticks around.</summary>
[Injectable]
public class RaidRouter(JsonUtil jsonUtil, ISptLogger<RaidRouter> logger) : StaticRouter(jsonUtil,
[
    new RouteAction("/fuckingaround/raid", (_, info, sessionId, _, _) =>
    {
        bool active = ((RaidRequest)info).Active;
        if (active && Patches.Ready)
        {
            Raids.Active[sessionId] = true;
            logger.Info("[Fucking Around] This raid doesn't count, all of your loot stays on you");
        }
        else
        {
            Raids.Active.TryRemove(sessionId, out _);
        }

        return new ValueTask<object>($"{{\"ok\":{(Patches.Ready ? "true" : "false")}}}");
    }, typeof(RaidRequest))
]);

[Injectable(TypePriority = OnLoadOrder.PostLoad)]
public class Patches(ISptLogger<Patches> logger) : IOnLoad
{
    public static bool Ready { get; private set; }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            AbstractPatch[] patches =
                [new RaidEndPatch(), new InsurancePatch(), new DeleteInventoryPatch(), new LostItemsPatch()];
            foreach (AbstractPatch patch in patches)
            {
                patch.Enable();

                // Enabling can fail without an error, and then someone loses their gear
                if (!patch.IsActive)
                {
                    throw new InvalidOperationException($"{patch.GetType().Name} is not active");
                }
            }

            Ready = true;
            logger.Info("[Fucking Around] Ready");
        }
        catch (Exception ex)
        {
            logger.Error($"[Fucking Around] Failed to load, you will lose your loot like normal: {ex}");
        }

        return Task.CompletedTask;
    }
}

public class RaidEndPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(LocationLifecycleService), "HandlePostRaidPmc");

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, bool isTransfer)
    {
        // Going to another map is still the same raid
        if (!isTransfer)
        {
            Raids.Active.TryRemove(sessionId, out _);
        }
    }
}

/// <summary>Insurance would send a second copy of everything that stays on the player.</summary>
public class InsurancePatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(LocationLifecycleService), "HandleInsuredItemLostEvent");

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, PmcData preRaidPmcProfile, EndLocalRaidRequestData request)
    {
        if (!Raids.Active.ContainsKey(sessionId) || request.LostInsuredItems == null)
        {
            return;
        }

        // Despite its name, the profile already has the items from the end of the raid
        var kept = (preRaidPmcProfile.Inventory?.Items ?? []).Select(item => item.Id).ToHashSet();
        List<Item> lost = request.LostInsuredItems.Where(item => !kept.Contains(item.Id)).ToList();
        AccessTools.Property(typeof(EndLocalRaidRequestData), nameof(request.LostInsuredItems)).SetValue(request, lost);
    }
}

/// <summary>Runs when the player died. Deletes what LostItemsPatch leaves over.</summary>
public class DeleteInventoryPatch : AbstractPatch
{
    [ThreadStatic]
    public static bool KeepItems;

    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(InRaidHelper), nameof(InRaidHelper.DeleteInventory));

    [PatchPrefix]
    public static void Prefix(PmcData pmcData, MongoId sessionId, out Dictionary<string, MongoId>? __state)
    {
        KeepItems = Raids.Active.ContainsKey(sessionId);
        __state = KeepItems ? pmcData.Inventory?.FastPanel : null;
    }

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, Dictionary<string, MongoId>? __state)
    {
        // The hotkeys still point at items that the player has
        if (KeepItems && __state != null && pmcData.Inventory != null)
        {
            pmcData.Inventory.FastPanel = __state;
        }

        KeepItems = false;
    }
}

public class LostItemsPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(InRaidHelper), "GetInventoryItemsLostOnDeath");

    [PatchPostfix]
    public static void Postfix(PmcData pmcProfile, ref IEnumerable<Item> __result)
    {
        if (!DeleteInventoryPatch.KeepItems)
        {
            return;
        }

        // Dying resets the quests for picking up quest items, so those have to go or they would be there twice
        string? questItems = pmcProfile.Inventory?.QuestRaidItems?.ToString();
        __result = __result.Where(item => questItems != null && item.ParentId == questItems).ToList();
    }
}
