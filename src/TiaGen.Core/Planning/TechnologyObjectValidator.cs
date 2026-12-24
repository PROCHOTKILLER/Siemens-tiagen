using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>PLC technology objects and their creation source.</summary>
    internal static class TechnologyObjectValidator
    {
        public static List<ResolvedTechnologyObjectSpec> Validate(
            PlanOutcome outcome,
            List<TechnologyObjectSpec> techObjects,
            HashSet<string> validAliases,
            string manifestDirectory,
            string basePath)
        {
            var resolved = new List<ResolvedTechnologyObjectSpec>();
            if (techObjects == null || techObjects.Count == 0) return resolved;

            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < techObjects.Count; i++)
            {
                var to = techObjects[i];
                string jPath = $"{basePath}.technologyObjects[{i}]";

                if (string.IsNullOrWhiteSpace(to.Name) || !ValidTiaNameRegex.IsMatch(to.Name))
                {
                    AddError(outcome, "PLAN_PLC_TO_NAME",
                        $"Invalid Technology Object name: '{to.Name}'.",
                        jPath + ".name");
                }
                else if (!seenNames.Add(to.Name))
                {
                    AddError(outcome, "PLAN_PLC_TO_DUP",
                        $"Duplicate Technology Object name: '{to.Name}'.",
                        jPath + ".name");
                }

                string absXml = ValidateCreationSource(outcome, to, validAliases, manifestDirectory, jPath);

                string ifExists = string.IsNullOrWhiteSpace(to.IfExists) ? "Replace" : to.IfExists;
                if (!AllowedIfExistsPolicies.Contains(ifExists) &&
                    !string.Equals(ifExists, "Update", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_PLC_TO_IFEXISTS",
                        $"Invalid ifExists policy '{ifExists}' for Technology Object '{to.Name}'. Allowed: Replace, Skip, Fail, Update.",
                        jPath + ".ifExists");
                }

                if (to.AutoNumber == false && (!to.Number.HasValue || to.Number.Value <= 0))
                {
                    AddError(outcome, "PLAN_PLC_TO_NUMBER",
                        $"Technology Object '{to.Name}' requires a positive 'number' when autoNumber is false.",
                        jPath + ".number");
                }

                resolved.Add(new ResolvedTechnologyObjectSpec
                {
                    Spec = to,
                    ImportXmlAbsolute = absXml
                });
            }

            return resolved;
        }

        /// <summary>Checks the single creation source; returns the absolute importXml path when that source is used.</summary>
        private static string ValidateCreationSource(
            PlanOutcome outcome,
            TechnologyObjectSpec to,
            HashSet<string> validAliases,
            string manifestDirectory,
            string jPath)
        {
            string ifExistsVal = string.IsNullOrWhiteSpace(to.IfExists) ? "Replace" : to.IfExists;
            bool isUpdateOnly = string.Equals(ifExistsVal, "Update", StringComparison.OrdinalIgnoreCase);

            bool hasType = !string.IsNullOrWhiteSpace(to.Type);
            bool hasXml = !string.IsNullOrWhiteSpace(to.ImportXml);
            bool hasCopy = to.FromMasterCopy != null;
            int sourceCount = (hasType ? 1 : 0) + (hasXml ? 1 : 0) + (hasCopy ? 1 : 0);

            string absXml = null;

            if (sourceCount == 0 && !isUpdateOnly)
            {
                AddError(outcome, "PLAN_PLC_TO_SOURCE",
                    $"Technology Object '{to.Name}' must specify one of: 'type'+'version', 'importXml', or 'fromMasterCopy' (or use ifExists: 'Update' to modify parameters of an existing TO).",
                    jPath);
            }
            else if (sourceCount > 1)
            {
                AddError(outcome, "PLAN_PLC_TO_SOURCE_AMBIGUOUS",
                    $"Technology Object '{to.Name}' specifies multiple creation sources; choose only one of 'type', 'importXml', or 'fromMasterCopy'.",
                    jPath);
            }
            else if (hasType)
            {
                if (string.IsNullOrWhiteSpace(to.Version) || !Version.TryParse(to.Version, out _))
                {
                    AddError(outcome, "PLAN_PLC_TO_VERSION",
                        $"Technology Object '{to.Name}' ('{to.Type}') requires a valid dotted 'version' (e.g. '2.4' or '6.0', got '{to.Version}').",
                        jPath + ".version");
                }
            }
            else if (hasXml)
            {
                absXml = ResolveAbsolute(to.ImportXml, manifestDirectory);
                if (!string.Equals(Path.GetExtension(absXml), ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_PLC_TO_XML_EXT",
                        $"Technology Object '{to.Name}' importXml must have '.xml' extension.",
                        jPath + ".importXml");
                }
                else if (!File.Exists(absXml))
                {
                    AddError(outcome, "PLAN_PLC_TO_XML_MISSING",
                        $"Technology Object XML file not found: {absXml}",
                        jPath + ".importXml");
                }
            }
            else if (hasCopy)
            {
                if (string.IsNullOrWhiteSpace(to.FromMasterCopy.Library) || !validAliases.Contains(to.FromMasterCopy.Library))
                {
                    AddError(outcome, "PLAN_PLC_TO_LIB_REF",
                        $"Technology Object '{to.Name}' references unknown library alias '{to.FromMasterCopy.Library}'.",
                        jPath + ".fromMasterCopy.library");
                }
                if (string.IsNullOrWhiteSpace(to.FromMasterCopy.Path))
                {
                    AddError(outcome, "PLAN_PLC_TO_LIB_PATH",
                        $"Technology Object '{to.Name}' fromMasterCopy.path is required.",
                        jPath + ".fromMasterCopy.path");
                }
            }

            return absXml;
        }
    }
}
