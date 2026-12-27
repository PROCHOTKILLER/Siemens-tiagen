using System;
using System.Collections.Generic;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Validates one LAD logic node, including its nested nodes, and records the diagnostics.
    /// </summary>
    internal static class LadLogicNodeValidator
    {
        private static readonly HashSet<string> AllowedLogicOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "no", "nc", "not", "and", "or", "p_trig", "n_trig",
            "cmp", "in_range", "out_range",
            "ton", "tof", "tp", "tonr",
            "ctu", "ctd", "ctud",
            "sr", "rs"
        };
        private static readonly HashSet<string> AllowedCmpOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "==", "!=", ">", ">=", "<", "<="
        };

        internal static void ValidateLogicNode(LadLogicNode node, List<DiagnosticIssue> issues, string path)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Op) || !AllowedLogicOps.Contains(node.Op))
            {
                LadValidator.AddError(issues, "LAD_LOGIC_OP",
                    TextFormat.Format(CoreText.Lad_InvalidLogicOp, node?.Op),
                    path);
                return;
            }

            string op = node.Op.ToLowerInvariant();
            switch (op)
            {
                case "no":
                case "nc":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        LadValidator.AddError(issues, "LAD_CONTACT_TAG", TextFormat.Format(CoreText.Lad_ContactTag, op), path);
                    break;
                case "not":
                    if (node.Items != null && node.Items.Count > 0)
                        ValidateItems(node, issues, path);
                    break;
                case "and":
                case "or":
                    ValidateGroup(node, op, issues, path);
                    break;
                case "p_trig":
                case "n_trig":
                    if (string.IsNullOrWhiteSpace(node.Mem))
                        LadValidator.AddError(issues, "LAD_EDGE_MEM", TextFormat.Format(CoreText.Lad_EdgeMemory, op), path);
                    break;
                case "cmp":
                    ValidateComparator(node, issues, path);
                    break;
                case "in_range":
                case "out_range":
                    if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                        LadValidator.AddError(issues, "LAD_RANGE_OPERANDS", TextFormat.Format(CoreText.Lad_RangeOperands, op), path);
                    break;
                case "ton":
                case "tof":
                case "tp":
                case "tonr":
                    ValidateTimer(node, op, issues, path);
                    break;
                case "ctu":
                case "ctd":
                case "ctud":
                    ValidateCounter(node, op, issues, path);
                    break;
                case "sr":
                case "rs":
                    ValidateFlipFlop(node, op, issues, path);
                    break;
            }
        }

        private static void ValidateItems(LadLogicNode node, List<DiagnosticIssue> issues, string path)
        {
            for (int i = 0; i < node.Items.Count; i++)
                ValidateLogicNode(node.Items[i], issues, $"{path}.items[{i}]");
        }

        private static void ValidateGroup(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (node.Items == null || node.Items.Count < 2)
            {
                LadValidator.AddError(issues, "LAD_GROUP_ITEMS",
                    TextFormat.Format(CoreText.Lad_GroupItems, op),
                    path);
            }
            else
            {
                ValidateItems(node, issues, path);
            }
        }

        private static void ValidateComparator(LadLogicNode node, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Cmp) || !AllowedCmpOps.Contains(node.Cmp))
                LadValidator.AddError(issues, "LAD_CMP_OP", TextFormat.Format(CoreText.Lad_InvalidComparator, node.Cmp), path);
            if (string.IsNullOrWhiteSpace(node.Left) || string.IsNullOrWhiteSpace(node.Right))
                LadValidator.AddError(issues, "LAD_CMP_OPERANDS", CoreText.Lad_ComparatorOperands, path);
        }

        private static void ValidateTimer(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_TIMER_INST", TextFormat.Format(CoreText.Lad_TimerInstance, op), path);
            if (string.IsNullOrWhiteSpace(node.Pt))
                LadValidator.AddError(issues, "LAD_TIMER_PT", TextFormat.Format(CoreText.Lad_TimerPreset, op), path);
        }

        private static void ValidateCounter(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_COUNTER_INST", TextFormat.Format(CoreText.Lad_CounterInstance, op), path);
            if (string.IsNullOrWhiteSpace(node.Pv))
                LadValidator.AddError(issues, "LAD_COUNTER_PV", TextFormat.Format(CoreText.Lad_CounterPreset, op), path);
        }

        private static void ValidateFlipFlop(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Tag))
                LadValidator.AddError(issues, "LAD_FLIPFLOP_TAG", TextFormat.Format(CoreText.Lad_FlipFlopTag, op), path);
            if (string.IsNullOrWhiteSpace(node.Reset) && node.ResetLogic == null &&
                string.IsNullOrWhiteSpace(node.Set) && node.SetLogic == null)
            {
                LadValidator.AddError(issues, "LAD_FLIPFLOP_PIN", TextFormat.Format(CoreText.Lad_FlipFlopPin, op), path);
            }
            if (node.ResetLogic != null)
                ValidateLogicNode(node.ResetLogic, issues, path + ".resetLogic");
            if (node.SetLogic != null)
                ValidateLogicNode(node.SetLogic, issues, path + ".setLogic");
        }
    }
}
