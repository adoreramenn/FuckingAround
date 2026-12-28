using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Communications;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FuckingAround;

[BepInPlugin("com.ramen.fuckingaround", "Fucking Around", "1.0.0")]
[BepInDependency("com.sptushonka.core")]
public class Plugin : BasePlugin
{
    public static ManualLogSource LogSource;

    public override void Load()
    {
        LogSource = Log;
        try
        {
            new RaidStartPatch().Enable();
            new PanelSetPatch().Enable();
            new PanelBlockPatch().Enable();
            Log.LogInfo("Fucking Around loaded");
        }
        catch (Exception ex)
        {
            Log.LogError($"Failed to enable: {ex}");
        }
    }
}

public static class Checkbox
{
    private const string RowName = "FuckingAroundToggle";
    private const string BossForceRowName = "BossForceToggle";
    private const string Label = "Fucking around?";

    /// <summary>Isn't saved, so nobody forgets that it's on.</summary>
    public static bool Checked;

    private static bool _raidStarted;

    /// <summary>Tells the server before every raid, also when the box is not checked.</summary>
    public static void RaidStarts(bool pmc)
    {
        _raidStarted = true;
        bool active = Checked && pmc;
        bool ok = false;
        try
        {
            ok = RequestHandler.PostJson("/fuckingaround/raid", $"{{\"active\":{(active ? "true" : "false")}}}")
                ?.Contains("\"ok\":true") == true;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"The server didn't answer: {ex}");
        }

        if (!active)
        {
            return;
        }

        if (ok)
        {
            Plugin.LogSource.LogInfo("Fucking around, loot is safe in this raid");
            NotificationManager.DisplayMessageNotification("Fucking around: you keep your loot in this raid",
                ENotificationDurationType.Long, ENotificationIconType.Default, new Il2CppSystem.Nullable<Color>());
        }
        else
        {
            Plugin.LogSource.LogError("The server half didn't respond, loot is NOT safe in this raid");
            NotificationManager.DisplayWarningNotification(
                "Fucking around isn't working, you WILL lose your loot if you die!", ENotificationDurationType.Long);
        }
    }

    public static void Show(LocationInfoPanel panel)
    {
        try
        {
            UpdatableToggle original = panel._onlineModeToggle;
            if (original == null || panel._location == null)
            {
                return;
            }

            // Back at the map after a raid. The next one counts again.
            if (_raidStarted)
            {
                _raidStarted = false;
                Checked = false;
            }

            Transform row = original.transform.parent;
            Transform rows = row.parent;
            Transform mine = rows.Find(RowName);
            if (mine == null)
            {
                mine = Create(original, row, rows);
            }

            // Below the boxes of Boss Force, if there are any
            Transform bossForce = rows.Find(BossForceRowName);
            Transform above = bossForce != null ? bossForce : row;
            if (mine.GetSiblingIndex() != above.GetSiblingIndex() + 1)
            {
                mine.SetAsLastSibling();
                mine.SetSiblingIndex(above.GetSiblingIndex() + 1);
            }

            // Dead scavs are gone with everything they had, there is nothing to keep
            mine.gameObject.SetActive(panel._chosenSideType == ESideType.Pmc);
            mine.GetComponentInChildren<UpdatableToggle>(true).SetIsOnWithoutNotify(Checked);

            // The rows can be hidden when the game has no use for its own toggle
            GameObject group = panel._pveServerModePanel;
            if (group != null && group.transform != row && mine.IsChildOf(group.transform))
            {
                group.SetActive(true);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Couldn't show the checkbox: {ex}");
        }
    }

    /// <summary>A copy of the game's own toggle on this screen, without everything that belongs to the original.</summary>
    private static Transform Create(UpdatableToggle original, Transform row, Transform rows)
    {
        GameObject copy = UnityEngine.Object.Instantiate(row.gameObject, rows, false);
        copy.name = RowName;

        UpdatableToggle toggle = copy.GetComponentInChildren<UpdatableToggle>(true);
        foreach (UpdatableToggle other in copy.GetComponentsInChildren<UpdatableToggle>(true))
        {
            if (other.name == original.name)
            {
                toggle = other;
                break;
            }
        }

        foreach (UiElementBlocker blocker in copy.GetComponentsInChildren<UiElementBlocker>(true))
        {
            Graphic graphic = blocker.Graphic;
            if (graphic != null && !graphic.transform.IsChildOf(toggle.transform))
            {
                graphic.raycastTarget = false;
            }

            blocker.enabled = false;
        }

        foreach (CanvasGroup group in copy.GetComponentsInChildren<CanvasGroup>(true))
        {
            group.alpha = 1f;
            group.interactable = true;
            group.blocksRaycasts = true;
        }

        foreach (HoverTooltipAreaBase tooltip in copy.GetComponentsInChildren<HoverTooltipAreaBase>(true))
        {
            tooltip.enabled = false;
        }

        // Would put the old text back
        foreach (LocalizedText text in copy.GetComponentsInChildren<LocalizedText>(true))
        {
            UnityEngine.Object.DestroyImmediate(text);
        }

        foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!text.transform.IsChildOf(toggle.transform))
            {
                text.alpha = 0f;
            }
        }

        TMP_Text label = toggle.GetComponentInChildren<TMP_Text>(true);
        label.text = Label;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        toggle.interactable = true;
        toggle.onValueChanged = new Toggle.ToggleEvent();
        Action<bool> changed = on => Checked = on;
        toggle.onValueChanged.AddListener(changed);
        toggle.Bind(changed);

        Plugin.LogSource.LogInfo("Checkbox added to the map screen");
        return copy.transform;
    }
}

public class PanelSetPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LocationInfoPanel), nameof(LocationInfoPanel.Set));

    [PatchPostfix]
    public static void Postfix(LocationInfoPanel __instance) => Checkbox.Show(__instance);
}

public class PanelBlockPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LocationInfoPanel), nameof(LocationInfoPanel.HandlePveServerModeBlock));

    [PatchPostfix]
    public static void Postfix(LocationInfoPanel __instance) => Checkbox.Show(__instance);
}

public class RaidStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LocalGameMatching));

    [PatchPrefix]
    public static void Prefix(TarkovApplication __instance)
    {
        try
        {
            Checkbox.RaidStarts(__instance._raidSettings?.IsPmc == true);
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError(ex);
        }
    }
}
