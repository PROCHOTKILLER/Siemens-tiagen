using System;
using System.Collections.Generic;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Declarative HMI templates, popups and screens with their items and events.</summary>
    internal static class HmiScreenValidator
    {
        private static readonly HashSet<string> AllowedHmiItemKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TextField", "Rectangle", "Button", "IOField", "SymbolicIOField", "Switch"
        };

        private static readonly HashSet<string> AllowedHmiEventFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ActivateScreen", "ShowPopupScreen", "ClosePopup", "SetBit", "ResetBit", "InvertBit", "SetTag", "IncreaseTag", "DecreaseTag"
        };

        public static void Validate(
            PlanOutcome outcome,
            List<HmiScreenSpec> list,
            string basePath,
            string kindLabel)
        {
            if (list == null || list.Count == 0) return;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int j = 0; j < list.Count; j++)
            {
                var scr = list[j];
                string p = $"{basePath}[{j}]";
                if (string.IsNullOrWhiteSpace(scr.Name))
                    AddError(outcome, "PLAN_HMI_SCREEN_NAME", $"HMI {kindLabel} name is required.", p + ".name");
                else if (!seen.Add(scr.Name))
                    AddError(outcome, "PLAN_HMI_SCREEN_DUP", $"Duplicate HMI {kindLabel} name: '{scr.Name}'.", p + ".name");

                if (scr.Width <= 0 || scr.Height <= 0)
                    AddError(outcome, "PLAN_HMI_SCREEN_SIZE", $"HMI {kindLabel} '{scr.Name}' must have positive width and height.", p);

                ValidateItems(outcome, scr, p, kindLabel);
            }
        }

        private static void ValidateItems(PlanOutcome outcome, HmiScreenSpec scr, string p, string kindLabel)
        {
            for (int k = 0; k < (scr.Items?.Count ?? 0); k++)
            {
                var item = scr.Items[k];
                string ip = $"{p}.items[{k}]";
                string itemKind = string.IsNullOrWhiteSpace(item.Kind) ? "TextField" : item.Kind.Trim();
                if (!AllowedHmiItemKinds.Contains(itemKind))
                {
                    AddError(outcome, "PLAN_HMI_ITEM_KIND",
                        $"Unsupported HMI screen item kind '{itemKind}' on {kindLabel} '{scr.Name}'. Allowed: TextField, Rectangle, Button, IOField, SymbolicIOField, Switch.",
                        ip + ".kind");
                }

                if (string.Equals(itemKind, "SymbolicIOField", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrWhiteSpace(item.TextList))
                {
                    AddError(outcome, "PLAN_HMI_SYMIO_TEXTLIST",
                        $"SymbolicIOField '{item.Name ?? ("#" + k)}' on {kindLabel} '{scr.Name}' requires 'textList'.",
                        ip + ".textList");
                }

                foreach (var ev in item.Events ?? new List<HmiEventSpec>())
                {
                    foreach (var act in ev.Actions ?? new List<HmiActionSpec>())
                    {
                        if (string.IsNullOrWhiteSpace(act.Function) || !AllowedHmiEventFunctions.Contains(act.Function.Trim()))
                        {
                            AddError(outcome, "PLAN_HMI_EVENT_FUNC",
                                $"Unsupported HMI event action '{act.Function}' on {kindLabel} '{scr.Name}'. Allowed: ActivateScreen, ShowPopupScreen, ClosePopup, SetBit, ResetBit, InvertBit, SetTag, IncreaseTag, DecreaseTag.",
                                ip + ".events");
                        }
                    }
                }
            }
        }
    }
}
