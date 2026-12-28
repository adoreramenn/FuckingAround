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

[BepInPlugin("com.ramen.fuckingaround", "Fucking Around", "1.0.1")]
[BepInDependency("com.sptushonka.core")]
[BepInDependency("com.local.bossforce", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public static ManualLogSource LogSource;

    public override void Load()
    {
        LogSource = Log;
        try
        {
            AddComponent<CheckboxUpdater>();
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
    private const string BoxName = "FuckingAroundBox";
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
        Transform bossForce = row.parent.Find(BossForceRowName);
        Transform box = bossForce != null ? NextToBossForce(bossForce) : OwnRow(panel, original, row);
        if (box == null)
        {
            return;
        }

        // Dead scavs are gone with everything they had, there is nothing to keep
        box.gameObject.SetActive(panel._chosenSideType == ESideType.Pmc);
        box.GetComponentInChildren<UpdatableToggle>(true).SetIsOnWithoutNotify(Checked);
    }

    /// <summary>
    /// Boss Force has a line for Black Division that floats above its other boxes. There is room to the right of it.
    /// </summary>
    private static Transform NextToBossForce(Transform bossForce)
    {
        Transform boxes = bossForce.Find("Boxes");
        Transform blackDivision = boxes == null ? null : boxes.Find("BlackDivisionBox");
        if (blackDivision == null)
        {
            Plugin.LogSource.LogWarning("This version of Boss Force has other boxes, can't add the checkbox");
            return null;
        }

        Transform mine = boxes.Find(BoxName);
        if (mine == null)
        {
            GameObject copy = UnityEngine.Object.Instantiate(blackDivision.gameObject, boxes, false);
            Setup(copy.GetComponent<UpdatableToggle>());
            mine = copy.transform;
        }

        // Black Division isn't on every map
        RectTransform left = blackDivision.GetComponent<RectTransform>();
        float x = left.anchoredPosition.x;
        if (blackDivision.gameObject.activeSelf)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(left);
            x += left.rect.width + 20f;
        }

        mine.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, left.anchoredPosition.y);
        return mine;
    }

    /// <summary>Without Boss Force, take the place of the game's own toggle. It does nothing in SPT.</summary>
    private static Transform OwnRow(LocationInfoPanel panel, UpdatableToggle original, Transform row)
    {
        Transform mine = row.parent.Find(RowName);
        if (mine == null)
        {
            mine = Create(original, row, row.parent);
        }

        row.gameObject.SetActive(false);
        GameObject group = panel._pveServerModePanel;
        if (group != null && group.transform != row && mine.IsChildOf(group.transform))
        {
            group.SetActive(true);
        }

        return mine;
    }

    private static void Setup(UpdatableToggle toggle)
    {
        toggle.name = BoxName;
        TMP_Text label = toggle.GetComponentInChildren<TMP_Text>(true);
        label.text = Label;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        Action<bool> changed = on => Checked = on;
        toggle.interactable = true;
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.onValueChanged.AddListener(changed);
        toggle.Bind(changed);
        Plugin.LogSource.LogInfo("Checkbox added to the map screen");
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

        // The row stretches its toggle, a layout group gives it a normal size
        GameObject boxes = new("Boxes");
        boxes.AddComponent<RectTransform>();
        boxes.transform.SetParent(toggle.transform.parent, false);
        boxes.transform.SetSiblingIndex(toggle.transform.GetSiblingIndex());
        var layout = boxes.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        toggle.transform.SetParent(boxes.transform, false);
        toggle.gameObject.SetActive(true);
        Setup(toggle);
        return copy.transform;
    }
}

/// <summary>Waits a frame, so that the game and Boss Force are done with the screen no matter who goes first.</summary>
public class CheckboxUpdater(IntPtr pointer) : MonoBehaviour(pointer)
{
    public static LocationInfoPanel Panel;

    public void Update()
    {
        LocationInfoPanel panel = Panel;
        if (panel is null)
        {
            return;
        }

        Panel = null;
        try
        {
            if (panel != null)
            {
                Checkbox.Show(panel);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Couldn't show the checkbox: {ex}");
        }
    }
}

public class PanelSetPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LocationInfoPanel), nameof(LocationInfoPanel.Set));

    [PatchPostfix]
    public static void Postfix(LocationInfoPanel __instance) => CheckboxUpdater.Panel = __instance;
}

public class PanelBlockPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LocationInfoPanel), nameof(LocationInfoPanel.HandlePveServerModeBlock));

    [PatchPostfix]
    public static void Postfix(LocationInfoPanel __instance) => CheckboxUpdater.Panel = __instance;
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
