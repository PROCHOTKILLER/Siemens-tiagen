using System;
using System.Collections.Generic;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Validates one LAD output instruction, including its chained 'then' outputs, and records the diagnostics.
    /// </summary>
    internal static class LadOutputNodeValidator
    {
        private static readonly HashSet<string> AllowedOutputOps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "coil", "ncoil", "set", "reset", "sr", "rs",
            "move",
            "ton", "tof", "tp", "tonr",
            "ctu", "ctd", "ctud",
            "add", "sub", "mul", "div", "mod",
            "max", "min", "limit",
            "convert", "norm_x", "scale_x",
            "call"
        };
        private static readonly HashSet<string> AllowedParamSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Input", "Output", "InOut", "Return"
        };

        internal static void ValidateOutputNode(LadOutputNode node, List<DiagnosticIssue> issues, string path)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Op) || !AllowedOutputOps.Contains(node.Op))
            {
                LadValidator.AddError(issues, "LAD_OUTPUT_OP",
                    $"Invalid output op '{node?.Op}'. Allowed: coil, ncoil, set, reset, sr, rs, move, ton, tof, tp, tonr, ctu, ctd, ctud, add, sub, mul, div, mod, max, min, limit, convert, norm_x, scale_x, call.",
                    path);
                return;
            }

            ValidateInstruction(node, node.Op.ToLowerInvariant(), issues, path);

            if (node.Then != null && node.Then.Count > 0)
            {
                for (int i = 0; i < node.Then.Count; i++)
                    ValidateOutputNode(node.Then[i], issues, $"{path}.then[{i}]");
            }
        }

        private static void ValidateInstruction(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            switch (op)
            {
                case "coil":
                case "ncoil":
                case "set":
                case "reset":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        LadValidator.AddError(issues, "LAD_COIL_TAG", $"Output '{op}' requires a non-empty 'tag'.", path);
                    break;
                case "sr":
                case "rs":
                    ValidateFlipFlop(node, op, issues, path);
                    break;
                case "move":
                    if (string.IsNullOrWhiteSpace(node.From) || string.IsNullOrWhiteSpace(node.To))
                        LadValidator.AddError(issues, "LAD_MOVE_ARGS", "MOVE requires both 'from' and 'to'.", path);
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
                case "add":
                case "mul":
                case "max":
                case "min":
                    ValidateListMath(node, op, issues, path);
                    break;
                case "sub":
                case "div":
                case "mod":
                    ValidatePairMath(node, op, issues, path);
                    break;
                case "limit":
                    ValidateLimit(node, issues, path);
                    break;
                case "convert":
                    ValidateConvert(node, issues, path);
                    break;
                case "norm_x":
                case "scale_x":
                    ValidateScale(node, op, issues, path);
                    break;
                case "call":
                    ValidateCall(node, issues, path);
                    break;
            }
        }

        private static void ValidateFlipFlop(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Tag))
                LadValidator.AddError(issues, "LAD_FLIPFLOP_TAG", $"Flip-flop '{op}' requires operand 'tag'.", path);
            if (string.IsNullOrWhiteSpace(node.Reset) && node.ResetLogic == null &&
                string.IsNullOrWhiteSpace(node.Set) && node.SetLogic == null)
            {
                LadValidator.AddError(issues, "LAD_FLIPFLOP_PIN", $"Flip-flop '{op}' requires 'reset'/'resetLogic' (or explicit 'set'/'setLogic').", path);
            }
            if (node.ResetLogic != null)
                LadLogicNodeValidator.ValidateLogicNode(node.ResetLogic, issues, path + ".resetLogic");
            if (node.SetLogic != null)
                LadLogicNodeValidator.ValidateLogicNode(node.SetLogic, issues, path + ".setLogic");
        }

        private static void ValidateTimer(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_TIMER_INST", $"Timer '{op}' requires 'instance'.", path);
            if (string.IsNullOrWhiteSpace(node.Pt))
                LadValidator.AddError(issues, "LAD_TIMER_PT", $"Timer '{op}' requires preset time 'pt'.", path);
        }

        private static void ValidateCounter(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Instance))
                LadValidator.AddError(issues, "LAD_COUNTER_INST", $"Counter '{op}' requires 'instance'.", path);
            if (string.IsNullOrWhiteSpace(node.Pv))
                LadValidator.AddError(issues, "LAD_COUNTER_PV", $"Counter '{op}' requires preset value 'pv'.", path);
        }

        private static void ValidateListMath(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            bool hasList = node.Inputs != null && node.Inputs.Count >= 2;
            bool hasPair = !string.IsNullOrWhiteSpace(node.In1) && !string.IsNullOrWhiteSpace(node.In2);
            if (!hasList && !hasPair)
                LadValidator.AddError(issues, "LAD_MATH_ARGS", $"Math instruction '{op}' requires either 'in1'+'in2' or 'inputs' with at least 2 operands.", path);
            ValidateMathOut(node, op, issues, path);
        }

        private static void ValidatePairMath(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.In1) || string.IsNullOrWhiteSpace(node.In2))
                LadValidator.AddError(issues, "LAD_MATH_ARGS", $"Math instruction '{op}' requires both 'in1' and 'in2'.", path);
            ValidateMathOut(node, op, issues, path);
        }

        private static void ValidateMathOut(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                LadValidator.AddError(issues, "LAD_MATH_OUT", $"Math instruction '{op}' requires 'out'.", path);
        }

        private static void ValidateLimit(LadOutputNode node, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                LadValidator.AddError(issues, "LAD_LIMIT_ARGS", "LIMIT requires 'min', 'value', and 'max'.", path);
            if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                LadValidator.AddError(issues, "LAD_LIMIT_OUT", "LIMIT requires 'out'.", path);
        }

        private static void ValidateConvert(LadOutputNode node, List<DiagnosticIssue> issues, string path)
        {
            string src = node.From ?? node.In1 ?? node.Value;
            string dst = node.Out ?? node.To;
            if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(dst))
                LadValidator.AddError(issues, "LAD_CONVERT_ARGS", "CONVERT requires source ('from'/'in1') and destination ('to'/'out').", path);
            if (string.IsNullOrWhiteSpace(node.SrcType) || string.IsNullOrWhiteSpace(node.DestType))
                LadValidator.AddError(issues, "LAD_CONVERT_TYPES", "CONVERT requires both 'srcType' and 'destType'.", path);
        }

        private static void ValidateScale(LadOutputNode node, string op, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                LadValidator.AddError(issues, "LAD_SCALE_ARGS", $"Instruction '{op}' requires 'min', 'value', and 'max'.", path);
            if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                LadValidator.AddError(issues, "LAD_SCALE_OUT", $"Instruction '{op}' requires 'out'.", path);
        }

        private static void ValidateCall(LadOutputNode node, List<DiagnosticIssue> issues, string path)
        {
            if (string.IsNullOrWhiteSpace(node.Block))
                LadValidator.AddError(issues, "LAD_CALL_BLOCK", "Call output requires 'block' name.", path);

            string bType = string.IsNullOrWhiteSpace(node.BlockType) ? "FB" : node.BlockType;
            bool isFb = string.Equals(bType, "FB", StringComparison.OrdinalIgnoreCase);
            bool isFc = string.Equals(bType, "FC", StringComparison.OrdinalIgnoreCase);
            bool isSysFb = string.Equals(bType, "SystemFB", StringComparison.OrdinalIgnoreCase);
            if (!isFb && !isFc && !isSysFb)
            {
                LadValidator.AddError(issues, "LAD_CALL_TYPE", $"Call blockType must be 'FB', 'FC', or 'SystemFB' (got '{bType}').", path);
            }
            else if ((isFb || isSysFb) && string.IsNullOrWhiteSpace(node.Instance))
            {
                LadValidator.AddError(issues, "LAD_CALL_INST", $"FB/SystemFB call to '{node.Block}' requires 'instance' (Instance DB or #MultiInstance).", path);
            }

            foreach (var p in node.Parameters ?? new List<LadCallParamSpec>())
            {
                if (string.IsNullOrWhiteSpace(p.Name))
                    LadValidator.AddError(issues, "LAD_CALL_PARAM_NAME", "Call parameter name is required.", path);
                if (string.IsNullOrWhiteSpace(p.Section) || !AllowedParamSections.Contains(p.Section))
                    LadValidator.AddError(issues, "LAD_CALL_PARAM_SEC", $"Invalid parameter section '{p.Section}' on '{p.Name}'.", path);
            }
        }
    }
}
