using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CombatExtended.ExtendedLoadout;

[HarmonyPatch(typeof(Dialog_ManageLoadouts))]
[HotSwappable]
public static class HideButtons_PersonalLoadout_Patch
{
    static bool Prepare() => ExtendedLoadoutMod.Instance.useMultiLoadouts;

    private static readonly HashSet<string> SharedLoadoutButtons = new()
    {
        "CE_SelectLoadout",
        "CE_NewLoadout",
        "CE_CopyLoadout",
        "CE_DeleteLoadout",
        "CE_LoadLoadout"
    };

    private static readonly HashSet<string> PersonalLoadoutButtons = new()
    {
        "CE_SaveLoadout",
        "CE_ParentLoadout"
    };

    public static bool SharedLoadoutButton(Rect rect, string label, bool drawBackground, bool doMouseoverSound, bool active, TextAnchor? overrideTextAnchor, Dialog_ManageLoadouts instance)
    {
        if (instance is Dialog_ManageLoadouts_Extended {IsPersonalLoadout: true})
        {
            return false;
        }
        return Widgets.ButtonText(rect, label, drawBackground, doMouseoverSound, active, overrideTextAnchor);
    }

    public static bool PersonalLoadoutButton(Rect rect, string label, bool drawBackground, bool doMouseoverSound, bool active, TextAnchor? overrideTextAnchor, Dialog_ManageLoadouts instance)
    {
        if (instance is Dialog_ManageLoadouts_Extended {IsPersonalLoadout: true})
        {
            rect.x -= SharedLoadoutButtons.Count * (rect.width + Dialog_ManageLoadouts._margin);
        }
        return Widgets.ButtonText(rect, label, drawBackground, doMouseoverSound, active, overrideTextAnchor);
    }

    public static void DrawNameFieldNew(Dialog_ManageLoadouts instance, Rect canvas)
    {
        if (instance is Dialog_ManageLoadouts_Extended {IsPersonalLoadout: true} personalDialog)
        {
            Widgets.Label(canvas, personalDialog.PawnLabel);
            return;
        }
        string text = GUI.TextField(canvas, instance.CurrentLoadout.label);
        if (Dialog_ManageLoadouts.validNameRegex.IsMatch(text))
        {
            instance.CurrentLoadout.label = text;
        }
    }

    [HarmonyPatch(nameof(Dialog_ManageLoadouts.DoWindowContents))]
    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var buttonText = AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonText), new[] { typeof(Rect), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(TextAnchor?) });
        var sharedLoadoutButton = AccessTools.Method(typeof(HideButtons_PersonalLoadout_Patch), nameof(SharedLoadoutButton));
        var personalLoadoutButton = AccessTools.Method(typeof(HideButtons_PersonalLoadout_Patch), nameof(PersonalLoadoutButton));
        var drawNameField = AccessTools.Method(typeof(Dialog_ManageLoadouts), "DrawNameField");
        var drawNameFieldNew = AccessTools.Method(typeof(HideButtons_PersonalLoadout_Patch), nameof(DrawNameFieldNew));

        MethodInfo? replacement = null;
        int buttonsPatched = 0;
        bool nameFieldPatched = false;
        foreach (var ci in instructions)
        {
            if (ci.opcode == OpCodes.Ldstr && ci.operand is string key)
            {
                if (SharedLoadoutButtons.Contains(key))
                {
                    replacement = sharedLoadoutButton;
                }
                else if (PersonalLoadoutButtons.Contains(key))
                {
                    replacement = personalLoadoutButton;
                }
                yield return ci;
            }
            else if (replacement != null && ci.Calls(buttonText))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ci);
                yield return new CodeInstruction(OpCodes.Call, replacement);
                replacement = null;
                buttonsPatched++;
            }
            else if (ci.Calls(drawNameField))
            {
                yield return new CodeInstruction(OpCodes.Call, drawNameFieldNew);
                nameFieldPatched = true;
            }
            else
            {
                yield return ci;
            }
        }

        if (buttonsPatched != SharedLoadoutButtons.Count + PersonalLoadoutButtons.Count || !nameFieldPatched)
        {
            Log.Error($"buttonsPatched = {buttonsPatched}; nameFieldPatched = {nameFieldPatched}");
        }
    }
}

/// <summary>
/// Implemented PostClose in Dialog_ManageLoadouts class. Used for update Slots cache in Loadout_Multi
/// </summary>
[HotSwappable]
public class Dialog_ManageLoadouts_Extended : Dialog_ManageLoadouts
{
    private Pawn? _pawn;
    private Loadout? _pawnLoadout;
    private Vector2 _cardSize;
    private readonly bool _showCharacterCard;

    public Dialog_ManageLoadouts_Extended(Loadout loadout) : base(loadout)
    {
    }

    public Dialog_ManageLoadouts_Extended(Pawn pawn, Loadout loadout) : base(loadout)
    {
        _pawn = pawn;
        _pawnLoadout = loadout;
        _showCharacterCard = ExtendedLoadoutMod.Instance.showCharacterCard;
        if (_showCharacterCard)
        {
            _cardSize = CharacterCardUtility.PawnCardSize(pawn);
        }
        DbgLog.Msg($"cardSize: {_cardSize}");
    }

    public bool IsPersonalLoadout => _pawnLoadout != null && CurrentLoadout == _pawnLoadout;

    public string PawnLabel => _pawn?.LabelShortCap ?? string.Empty;

    public override Vector2 InitialSize
    {
        get
        {
            var ceSize = base.InitialSize;
            return !_showCharacterCard ? ceSize : new Vector2(ceSize.x + _cardSize.x + 50f, Mathf.Max(ceSize.y, _cardSize.y));
        }
    }

    public override void DoWindowContents(Rect canvas)
    {
        if (_showCharacterCard)
        {
            var ceSize = base.InitialSize;
            var cardRect = canvas.RightPartPixels(_cardSize.x);//new Rect(canvas.x + ceSize.x, canvas.y + ceSize.y, _cardSize.x, _cardSize.y);
            CharacterCardUtility.DrawCharacterCard(cardRect, _pawn);
            canvas = canvas.LeftPartPixels(ceSize.x);
             DbgLog.Msg($"ceSize: {ceSize}, cardRect: {cardRect}, pawn: {_pawn}");
        }

        base.DoWindowContents(canvas);
    }

    /// <summary>
    /// Notify all loadouts multi Dialog_ManageLoadouts closed
    /// </summary>
    public override void PostClose()
    {
        base.PostClose();

        LoadoutMulti_Manager.NotifyLoadoutsChanged();
    }
}