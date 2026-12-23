using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Lad
{
    public static class LadValidator
    {
        private static readonly Regex ValidTiaNameRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_\- ]{0,127}$", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedBlockTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OB", "FC", "FB"
        };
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

        public static LadBlockSpec LoadFromFile(string path)
        {
            string json = File.ReadAllText(path);
            var settings = new JsonSerializerSettings
            {
                ObjectCreationHandling = ObjectCreationHandling.Replace
            };
            var spec = JsonConvert.DeserializeObject<LadBlockSpec>(json, settings);
            if (spec == null)
                throw new InvalidDataException($"Failed to parse LAD specification JSON: {path}");
            return spec;
        }

        public static List<DiagnosticIssue> Validate(LadBlockSpec spec, string sourcePath = "$")
        {
            var issues = new List<DiagnosticIssue>();
            if (spec == null)
            {
                AddError(issues, "LAD_NULL", "LAD block specification is null.", sourcePath);
                return issues;
            }

            if (string.IsNullOrWhiteSpace(spec.BlockType) || !AllowedBlockTypes.Contains(spec.BlockType))
            {
                AddError(issues, "LAD_BLOCK_TYPE",
                    $"Invalid LAD blockType '{spec.BlockType}'. Allowed: OB, FC, FB.",
                    $"{sourcePath}.blockType");
            }

            if (string.IsNullOrWhiteSpace(spec.Name) || !ValidTiaNameRegex.IsMatch(spec.Name))
            {
                AddError(issues, "LAD_BLOCK_NAME",
                    $"Invalid TIA block name: '{spec.Name}'.",
                    $"{sourcePath}.name");
            }

            if (!spec.AutoNumber && (!spec.Number.HasValue || spec.Number.Value <= 0))
            {
                AddError(issues, "LAD_BLOCK_NUMBER",
                    "Explicit positive 'number' is required when autoNumber is false.",
                    $"{sourcePath}.number");
            }

            if (spec.CyclicTimeUs.HasValue && spec.CyclicTimeUs.Value <= 0)
            {
                AddError(issues, "LAD_CYCLIC_TIME",
                    "cyclicTimeUs must be a positive integer (microseconds).",
                    $"{sourcePath}.cyclicTimeUs");
            }

            ValidateInterface(spec, issues, sourcePath);

            if (spec.Networks == null || spec.Networks.Count == 0)
            {
                AddError(issues, "LAD_NO_NETWORKS",
                    $"LAD block '{spec.Name}' must contain at least one network.",
                    $"{sourcePath}.networks");
                return issues;
            }

            for (int i = 0; i < spec.Networks.Count; i++)
            {
                var net = spec.Networks[i];
                string netPath = $"{sourcePath}.networks[{i}]";

                if (net.Logic != null)
                    ValidateLogicNode(net.Logic, issues, netPath + ".logic");

                if (net.Outputs == null || net.Outputs.Count == 0)
                {
                    AddError(issues, "LAD_NET_NO_OUTPUT",
                        $"Network {i + 1} in '{spec.Name}' must have at least one output/instruction.",
                        netPath + ".outputs");
                    continue;
                }

                for (int j = 0; j < net.Outputs.Count; j++)
                {
                    ValidateOutputNode(net.Outputs[j], issues, $"{netPath}.outputs[{j}]");
                }
            }

            return issues;
        }

        private static void ValidateInterface(LadBlockSpec spec, List<DiagnosticIssue> issues, string sourcePath)
        {
            if (spec.Interface == null) return;

            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CheckMembers("input", spec.Interface.Input, seenNames, issues, sourcePath);
            CheckMembers("output", spec.Interface.Output, seenNames, issues, sourcePath);
            CheckMembers("inOut", spec.Interface.InOut, seenNames, issues, sourcePath);
            CheckMembers("static", spec.Interface.Static, seenNames, issues, sourcePath);
            CheckMembers("temp", spec.Interface.Temp, seenNames, issues, sourcePath);
            CheckMembers("constant", spec.Interface.Constant, seenNames, issues, sourcePath);

            bool isFb = string.Equals(spec.BlockType, "FB", StringComparison.OrdinalIgnoreCase);
            if (!isFb && spec.Interface.Static != null && spec.Interface.Static.Count > 0)
            {
                AddError(issues, "LAD_STATIC_NON_FB",
                    $"Block '{spec.Name}' of type '{spec.BlockType}' cannot declare Static interface members.",
                    $"{sourcePath}.interface.static");
            }
        }

        private static void CheckMembers(
            string section,
            List<LadMemberSpec> members,
            HashSet<string> seenNames,
            List<DiagnosticIssue> issues,
            string sourcePath)
        {
            if (members == null) return;
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                string mPath = $"{sourcePath}.interface.{section}[{i}]";
                if (string.IsNullOrWhiteSpace(m.Name))
                    AddError(issues, "LAD_MEMBER_NAME", "Interface member name is required.", mPath);
                else if (!seenNames.Add(m.Name))
                    AddError(issues, "LAD_MEMBER_DUP", $"Duplicate interface member name: '{m.Name}'.", mPath);

                if (string.IsNullOrWhiteSpace(m.DataType))
                    AddError(issues, "LAD_MEMBER_TYPE", $"Interface member '{m.Name}' is missing dataType.", mPath);
            }
        }

        private static void ValidateLogicNode(LadLogicNode node, List<DiagnosticIssue> issues, string path)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Op) || !AllowedLogicOps.Contains(node.Op))
            {
                AddError(issues, "LAD_LOGIC_OP",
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
                        AddError(issues, "LAD_CONTACT_TAG", $"Contact '{op}' requires a non-empty 'tag'.", path);
                    break;
                case "not":
                    if (node.Items != null && node.Items.Count > 0)
                    {
                        for (int i = 0; i < node.Items.Count; i++)
                            ValidateLogicNode(node.Items[i], issues, $"{path}.items[{i}]");
                    }
                    break;
                case "and":
                case "or":
                    if (node.Items == null || node.Items.Count < 2)
                    {
                        AddError(issues, "LAD_GROUP_ITEMS",
                            $"Logic group '{op}' requires at least 2 items.",
                            path);
                    }
                    else
                    {
                        for (int i = 0; i < node.Items.Count; i++)
                            ValidateLogicNode(node.Items[i], issues, $"{path}.items[{i}]");
                    }
                    break;
                case "p_trig":
                case "n_trig":
                    if (string.IsNullOrWhiteSpace(node.Mem))
                        AddError(issues, "LAD_EDGE_MEM", $"Edge trigger '{op}' requires edge memory bit 'mem'.", path);
                    break;
                case "cmp":
                    if (string.IsNullOrWhiteSpace(node.Cmp) || !AllowedCmpOps.Contains(node.Cmp))
                        AddError(issues, "LAD_CMP_OP", $"Invalid comparator '{node.Cmp}'. Allowed: ==, !=, >, >=, <, <=.", path);
                    if (string.IsNullOrWhiteSpace(node.Left) || string.IsNullOrWhiteSpace(node.Right))
                        AddError(issues, "LAD_CMP_OPERANDS", "Comparator requires both 'left' and 'right' operands.", path);
                    break;
                case "in_range":
                case "out_range":
                    if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                        AddError(issues, "LAD_RANGE_OPERANDS", $"Range comparator '{op}' requires 'min', 'value', and 'max'.", path);
                    break;
                case "ton":
                case "tof":
                case "tp":
                case "tonr":
                    if (string.IsNullOrWhiteSpace(node.Instance))
                        AddError(issues, "LAD_TIMER_INST", $"Timer '{op}' requires 'instance'.", path);
                    if (string.IsNullOrWhiteSpace(node.Pt))
                        AddError(issues, "LAD_TIMER_PT", $"Timer '{op}' requires preset time 'pt'.", path);
                    break;
                case "ctu":
                case "ctd":
                case "ctud":
                    if (string.IsNullOrWhiteSpace(node.Instance))
                        AddError(issues, "LAD_COUNTER_INST", $"Counter '{op}' requires 'instance'.", path);
                    if (string.IsNullOrWhiteSpace(node.Pv))
                        AddError(issues, "LAD_COUNTER_PV", $"Counter '{op}' requires preset value 'pv'.", path);
                    break;
                case "sr":
                case "rs":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        AddError(issues, "LAD_FLIPFLOP_TAG", $"Flip-flop '{op}' requires operand 'tag'.", path);
                    if (string.IsNullOrWhiteSpace(node.Reset) && node.ResetLogic == null &&
                        string.IsNullOrWhiteSpace(node.Set) && node.SetLogic == null)
                    {
                        AddError(issues, "LAD_FLIPFLOP_PIN", $"Flip-flop '{op}' requires 'reset'/'resetLogic' (or explicit 'set'/'setLogic').", path);
                    }
                    if (node.ResetLogic != null)
                        ValidateLogicNode(node.ResetLogic, issues, path + ".resetLogic");
                    if (node.SetLogic != null)
                        ValidateLogicNode(node.SetLogic, issues, path + ".setLogic");
                    break;
            }
        }

        private static void ValidateOutputNode(LadOutputNode node, List<DiagnosticIssue> issues, string path)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Op) || !AllowedOutputOps.Contains(node.Op))
            {
                AddError(issues, "LAD_OUTPUT_OP",
                    $"Invalid output op '{node?.Op}'. Allowed: coil, ncoil, set, reset, sr, rs, move, ton, tof, tp, tonr, ctu, ctd, ctud, add, sub, mul, div, mod, max, min, limit, convert, norm_x, scale_x, call.",
                    path);
                return;
            }

            string op = node.Op.ToLowerInvariant();
            switch (op)
            {
                case "coil":
                case "ncoil":
                case "set":
                case "reset":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        AddError(issues, "LAD_COIL_TAG", $"Output '{op}' requires a non-empty 'tag'.", path);
                    break;
                case "sr":
                case "rs":
                    if (string.IsNullOrWhiteSpace(node.Tag))
                        AddError(issues, "LAD_FLIPFLOP_TAG", $"Flip-flop '{op}' requires operand 'tag'.", path);
                    if (string.IsNullOrWhiteSpace(node.Reset) && node.ResetLogic == null &&
                        string.IsNullOrWhiteSpace(node.Set) && node.SetLogic == null)
                    {
                        AddError(issues, "LAD_FLIPFLOP_PIN", $"Flip-flop '{op}' requires 'reset'/'resetLogic' (or explicit 'set'/'setLogic').", path);
                    }
                    if (node.ResetLogic != null)
                        ValidateLogicNode(node.ResetLogic, issues, path + ".resetLogic");
                    if (node.SetLogic != null)
                        ValidateLogicNode(node.SetLogic, issues, path + ".setLogic");
                    break;
                case "move":
                    if (string.IsNullOrWhiteSpace(node.From) || string.IsNullOrWhiteSpace(node.To))
                        AddError(issues, "LAD_MOVE_ARGS", "MOVE requires both 'from' and 'to'.", path);
                    break;
                case "ton":
                case "tof":
                case "tp":
                case "tonr":
                    if (string.IsNullOrWhiteSpace(node.Instance))
                        AddError(issues, "LAD_TIMER_INST", $"Timer '{op}' requires 'instance'.", path);
                    if (string.IsNullOrWhiteSpace(node.Pt))
                        AddError(issues, "LAD_TIMER_PT", $"Timer '{op}' requires preset time 'pt'.", path);
                    break;
                case "ctu":
                case "ctd":
                case "ctud":
                    if (string.IsNullOrWhiteSpace(node.Instance))
                        AddError(issues, "LAD_COUNTER_INST", $"Counter '{op}' requires 'instance'.", path);
                    if (string.IsNullOrWhiteSpace(node.Pv))
                        AddError(issues, "LAD_COUNTER_PV", $"Counter '{op}' requires preset value 'pv'.", path);
                    break;
                case "add":
                case "mul":
                case "max":
                case "min":
                {
                    bool hasList = node.Inputs != null && node.Inputs.Count >= 2;
                    bool hasPair = !string.IsNullOrWhiteSpace(node.In1) && !string.IsNullOrWhiteSpace(node.In2);
                    if (!hasList && !hasPair)
                        AddError(issues, "LAD_MATH_ARGS", $"Math instruction '{op}' requires either 'in1'+'in2' or 'inputs' with at least 2 operands.", path);
                    if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                        AddError(issues, "LAD_MATH_OUT", $"Math instruction '{op}' requires 'out'.", path);
                    break;
                }
                case "sub":
                case "div":
                case "mod":
                    if (string.IsNullOrWhiteSpace(node.In1) || string.IsNullOrWhiteSpace(node.In2))
                        AddError(issues, "LAD_MATH_ARGS", $"Math instruction '{op}' requires both 'in1' and 'in2'.", path);
                    if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                        AddError(issues, "LAD_MATH_OUT", $"Math instruction '{op}' requires 'out'.", path);
                    break;
                case "limit":
                    if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                        AddError(issues, "LAD_LIMIT_ARGS", "LIMIT requires 'min', 'value', and 'max'.", path);
                    if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                        AddError(issues, "LAD_LIMIT_OUT", "LIMIT requires 'out'.", path);
                    break;
                case "convert":
                {
                    string src = node.From ?? node.In1 ?? node.Value;
                    string dst = node.Out ?? node.To;
                    if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(dst))
                        AddError(issues, "LAD_CONVERT_ARGS", "CONVERT requires source ('from'/'in1') and destination ('to'/'out').", path);
                    if (string.IsNullOrWhiteSpace(node.SrcType) || string.IsNullOrWhiteSpace(node.DestType))
                        AddError(issues, "LAD_CONVERT_TYPES", "CONVERT requires both 'srcType' and 'destType'.", path);
                    break;
                }
                case "norm_x":
                case "scale_x":
                    if (string.IsNullOrWhiteSpace(node.Min) || string.IsNullOrWhiteSpace(node.Value) || string.IsNullOrWhiteSpace(node.Max))
                        AddError(issues, "LAD_SCALE_ARGS", $"Instruction '{op}' requires 'min', 'value', and 'max'.", path);
                    if (string.IsNullOrWhiteSpace(node.Out) && string.IsNullOrWhiteSpace(node.To))
                        AddError(issues, "LAD_SCALE_OUT", $"Instruction '{op}' requires 'out'.", path);
                    break;
                case "call":
                    if (string.IsNullOrWhiteSpace(node.Block))
                        AddError(issues, "LAD_CALL_BLOCK", "Call output requires 'block' name.", path);

                    string bType = string.IsNullOrWhiteSpace(node.BlockType) ? "FB" : node.BlockType;
                    bool isFb = string.Equals(bType, "FB", StringComparison.OrdinalIgnoreCase);
                    bool isFc = string.Equals(bType, "FC", StringComparison.OrdinalIgnoreCase);
                    bool isSysFb = string.Equals(bType, "SystemFB", StringComparison.OrdinalIgnoreCase);
                    if (!isFb && !isFc && !isSysFb)
                    {
                        AddError(issues, "LAD_CALL_TYPE", $"Call blockType must be 'FB', 'FC', or 'SystemFB' (got '{bType}').", path);
                    }
                    else if ((isFb || isSysFb) && string.IsNullOrWhiteSpace(node.Instance))
                    {
                        AddError(issues, "LAD_CALL_INST", $"FB/SystemFB call to '{node.Block}' requires 'instance' (Instance DB or #MultiInstance).", path);
                    }

                    foreach (var p in node.Parameters ?? new List<LadCallParamSpec>())
                    {
                        if (string.IsNullOrWhiteSpace(p.Name))
                            AddError(issues, "LAD_CALL_PARAM_NAME", "Call parameter name is required.", path);
                        if (string.IsNullOrWhiteSpace(p.Section) || !AllowedParamSections.Contains(p.Section))
                            AddError(issues, "LAD_CALL_PARAM_SEC", $"Invalid parameter section '{p.Section}' on '{p.Name}'.", path);
                    }
                    break;
            }

            if (node.Then != null && node.Then.Count > 0)
            {
                for (int i = 0; i < node.Then.Count; i++)
                    ValidateOutputNode(node.Then[i], issues, $"{path}.then[{i}]");
            }
        }

        private static void AddError(List<DiagnosticIssue> issues, string code, string message, string path)
        {
            issues.Add(new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Message = message,
                Path = path
            });
        }
    }
}
