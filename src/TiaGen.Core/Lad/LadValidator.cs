using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using TiaGen.Core.Json;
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

        public static LadBlockSpec LoadFromFile(string path)
        {
            return StrictJson.Deserialize<LadBlockSpec>(File.ReadAllText(path), Path.GetFileName(path));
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

            ValidateNetworks(spec, issues, sourcePath);
            return issues;
        }

        private static void ValidateNetworks(LadBlockSpec spec, List<DiagnosticIssue> issues, string sourcePath)
        {
            for (int i = 0; i < spec.Networks.Count; i++)
            {
                var net = spec.Networks[i];
                string netPath = $"{sourcePath}.networks[{i}]";

                if (net.Logic != null)
                    LadLogicNodeValidator.ValidateLogicNode(net.Logic, issues, netPath + ".logic");

                if (net.Outputs == null || net.Outputs.Count == 0)
                {
                    AddError(issues, "LAD_NET_NO_OUTPUT",
                        $"Network {i + 1} in '{spec.Name}' must have at least one output/instruction.",
                        netPath + ".outputs");
                    continue;
                }

                for (int j = 0; j < net.Outputs.Count; j++)
                {
                    LadOutputNodeValidator.ValidateOutputNode(net.Outputs[j], issues, $"{netPath}.outputs[{j}]");
                }
            }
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

        internal static void AddError(List<DiagnosticIssue> issues, string code, string message, string path)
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
