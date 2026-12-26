using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks.Interface;
using Siemens.Engineering.SW.TechnologicalObjects;
using TiaGen.Core.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>Creates or updates technology objects such as PID_Compact and TO_SpeedAxis.</summary>
    internal static class TechnologyObjectApplier
    {
        public static void Apply(PlcSoftware plc, ResolvedPlcPlan plan, GlobalLibraryRegistry libraries, List<DiagnosticIssue> warnings)
        {
            List<ResolvedTechnologyObjectSpec> items = plan.ResolvedTechnologyObjects;
            if (items == null || items.Count == 0) return;

            TechnologicalInstanceDBComposition composition = plc.TechnologicalObjectGroup?.TechnologicalObjects
                ?? throw new NotSupportedException("PlcSoftware.TechnologicalObjectGroup is not available on this PLC.");

            foreach (ResolvedTechnologyObjectSpec item in items)
            {
                TechnologyObjectSpec spec = item.Spec;
                TechnologicalInstanceDB existing = composition.Find(spec.Name);
                bool update = IsPolicy(spec, "Update");

                if (existing != null && !update)
                {
                    if (IsPolicy(spec, "Skip")) continue;
                    if (IsPolicy(spec, "Fail"))
                        throw new InvalidOperationException($"Technology Object '{spec.Name}' already exists (ifExists='Fail').");
                    existing.Delete();
                    existing = null;
                }

                TechnologicalInstanceDB target = existing
                    ?? (string.IsNullOrWhiteSpace(item.ImportXmlAbsolute)
                        ? Create(composition, item, libraries, update)
                        : Import(plc, composition, item, plan, warnings));
                ApplyNumber(target, spec);
                foreach (KeyValuePair<string, object> parameter in spec.Parameters ?? new Dictionary<string, object>())
                    ApplyParameter(target, parameter.Key, parameter.Value);
            }
        }

        // The numbers are read again for every import, because technology objects may just have been deleted or created.
        private static TechnologicalInstanceDB Import(
            PlcSoftware plc, TechnologicalInstanceDBComposition composition, ResolvedTechnologyObjectSpec item, ResolvedPlcPlan plan, List<DiagnosticIssue> warnings)
        {
            using (var temp = new TempDirectory("to"))
            {
                string file = PlcObjectFinder.CollectNumbers(plc, plan).PrepareImport(item.ImportXmlAbsolute, temp, warnings);
                IList<TechnologicalInstanceDB> imported = composition.Import(new FileInfo(file), ImportOptions.Override);
                return Rename(imported.FirstOrDefault() ?? composition.Find(item.Spec.Name), item.Spec);
            }
        }

        private static TechnologicalInstanceDB Create(
            TechnologicalInstanceDBComposition composition, ResolvedTechnologyObjectSpec item, GlobalLibraryRegistry libraries, bool update)
        {
            TechnologyObjectSpec spec = item.Spec;
            if (spec.FromMasterCopy != null)
            {
                if (libraries == null)
                    throw new InvalidOperationException("GlobalLibraryRegistry is required when technologyObject.fromMasterCopy is used.");
                return Rename(composition.CreateFrom(libraries.ResolveMasterCopy(spec.FromMasterCopy.Library, spec.FromMasterCopy.Path)), spec);
            }

            if (string.IsNullOrWhiteSpace(spec.Type) || string.IsNullOrWhiteSpace(spec.Version))
            {
                throw new InvalidOperationException(update
                    ? $"Technology Object '{spec.Name}' was not found for ifExists='Update' and no creation source (type/version, importXml, or fromMasterCopy) was provided."
                    : $"Technology Object '{spec.Name}' has no creation source (type/version, importXml, or fromMasterCopy).");
            }

            try
            {
                return composition.Create(spec.Name, spec.Type, Version.Parse(spec.Version));
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                throw new InvalidOperationException(
                    $"Failed to create Technology Object '{spec.Name}' of type '{spec.Type}' version '{spec.Version}': {ex.Message}", ex);
            }
        }

        private static TechnologicalInstanceDB Rename(TechnologicalInstanceDB created, TechnologyObjectSpec spec)
        {
            if (created == null)
                throw new InvalidOperationException($"Technology Object '{spec.Name}' could not be created or resolved.");
            if (!string.IsNullOrWhiteSpace(spec.Name) && !string.Equals(created.Name, spec.Name, StringComparison.Ordinal))
                created.SetAttribute("Name", spec.Name);
            return created;
        }

        private static void ApplyNumber(TechnologicalInstanceDB target, TechnologyObjectSpec spec)
        {
            if (!spec.AutoNumber.HasValue) return;

            target.AutoNumber = spec.AutoNumber.Value;
            if (!spec.AutoNumber.Value && spec.Number > 0) target.Number = spec.Number.Value;
        }

        // Configuration parameters come first; other values are start values of interface members such as Retain.CtrlParams.Gain.
        private static void ApplyParameter(TechnologicalInstanceDB target, string name, object value)
        {
            TechnologicalParameter parameter = target.Parameters.Find(name);
            if (parameter != null)
            {
                SetParameter(parameter, value);
                return;
            }

            Member member = PlcMemberAccess.Find(target.Interface?.Members, name)
                ?? throw new InvalidOperationException(
                    $"Parameter or interface member '{name}' not found on Technology Object '{target.Name}' ({target.OfSystemLibElement} V{target.OfSystemLibVersion}).");
            member.SetAttribute("StartValue", PlcMemberAccess.FormatStartValue(value));
        }

        private static void SetParameter(TechnologicalParameter parameter, object value)
        {
            object current;
            try
            {
                current = parameter.Value;
            }
            catch (EngineeringException)
            {
                // Without a readable value the type is unknown; TIA Portal then checks the value as given.
                current = null;
            }

            object converted = ConvertLike(current, value);
            try
            {
                parameter.Value = converted;
            }
            catch (EngineeringException)
            {
                // Some parameters accept only the attribute. A value that is really wrong fails here as well.
                parameter.SetAttribute("Value", converted);
            }
        }

        /// <summary>Converts a manifest value to the type of the current value; TIA Portal rejects other types.</summary>
        private static object ConvertLike(object current, object value)
        {
            if (value == null || current == null || current.GetType().IsInstanceOfType(value)) return value;

            Type target = current.GetType();
            if (target.IsEnum)
                return value is string name ? Enum.Parse(target, name, ignoreCase: true) : Enum.ToObject(target, value);

            try
            {
                return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
            {
                // TIA Portal refuses the original value with a message that names the allowed range.
                return value;
            }
        }

        private static bool IsPolicy(TechnologyObjectSpec spec, string policy)
        {
            return string.Equals(spec.IfExists, policy, StringComparison.OrdinalIgnoreCase);
        }
    }
}
