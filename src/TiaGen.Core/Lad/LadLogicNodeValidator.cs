using System;
using System.Collections.Generic;
using TiaGen.Core.Reporting;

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
                    $"Invalid logic op '{node?.Op}'. Allowed: no, nc, not, and, or, p_trig, n_trig, cmp, in_range, out_range, ton, tof, tp, tonr, ctu, ctd, ctud, sr, rs.",
                    path);
                return;
            }

            string op = node.Op.ToLowerInvariant();
            switch (op)
            {
                case "no":
                case "nc":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        LadValidator.AddError(issues, "LAD_CONTACT_TAG", $"Contact '{op}' requires a non-empty 'tag'.", path);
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
                        LadValidator.AddError(issues, "LAD_EDGE_MEM", $"Edge trigger '{op}' requires edge memory bit 'mem'.", path);
                    break;
                case "cmp":
                    ValidateComparator(node, issues, path);
                    break;
                case "in_range":
                case "out_range":
                    if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                        LadValidator.AddError(issues, "LAD_RANGE_OPERANDS", $"Range comparator '{op}' requires 'min', 'value', and 'max'.", path);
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
                    $"Logic group '{op}' requires at least 2 items.",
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
                LadValidator.AddError(issues, "LAD_CMP_OP", $"Invalid comparator '{node.Cmp}'. Allowed: ==, !=, >, >=, <, <=.", path);
            if (string.IsNullOrWhiteSpace(node.Left) || string.IsNullOrWhiteSpace(node.Right))
                LadValidator.AddError(issues, "LAD_CMP_OPERANDS", "Comparator requires both 'left' and 'right' operands.", path);
        }

        private static void ValidateTimer(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_TIMER_INST", $"Timer '{op}' requires 'instance'.", path);
            if (string.IsNullOrWhiteSpace(node.Pt))
                LadValidator.AddError(issues, "LAD_TIMER_PT", $"Timer '{op}' requires preset time 'pt'.", path);
        }

        private static void ValidateCounter(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_COUNTER_INST", $"Counter '{op}' requires 'instance'.", path);
            if (string.IsNullOrWhiteSpace(node.Pv))
                LadValidator.AddError(issues, "LAD_COUNTER_PV", $"Counter '{op}' requires preset value 'pv'.", path);
        }

        private static void ValidateFlipFlop(LadLogicNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Tag))
                LadValidator.AddError(issues, "LAD_FLIPFLOP_TAG", $"Flip-flop '{op}' requires operand 'tag'.", path);
            if (string.IsNullOrWhiteSpace(node.Reset) && node.ResetLogic == null &&
                string.IsNullOrWhiteSpace(node.Set) && node.SetLogic == null)
            {
                LadValidator.AddError(issues, "LAD_FLIPFLOP_PIN", $"Flip-flop '{op}' requires 'reset'/'resetLogic' (or explicit 'set'/'setLogic').", path);
            }
            if (node.ResetLogic != null)
                ValidateLogicNode(node.ResetLogic, issues, path + ".resetLogic");
            if (node.SetLogic != null)
                ValidateLogicNode(node.SetLogic, issues, path + ".setLogic");
        }
    }
}
