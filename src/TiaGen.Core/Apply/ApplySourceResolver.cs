using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Apply
{
    /// <summary>
    /// Validates and resolves the source and Technology Object files of a patch and collects the block and type names they change.
    /// </summary>
    internal static class ApplySourceResolver
    {
        private const string LadExtension = ".lad.json";

        private static readonly HashSet<string> AllowedSourceExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".scl", ".udt", ".db", ".awl", ".xml", ".json"
        };

        internal static List<ResolvedSourceItem> ResolveSources(
            List<ExternalSourceSpec> sources,
            string baseDir,
            ApplyPlanOutcome outcome,
            ISet<string> affectedBlocks,
            ISet<string> affectedTypes)
        {
            const string jsonPath = "$.plc.sources";
            var resolved = new List<ResolvedSourceItem>();
            foreach (ExternalSourceSpec source in sources)
            {
                if (string.IsNullOrWhiteSpace(source.File))
                {
                    outcome.AddError("APPLY_SRC_EMPTY", CoreText.Apply_SourcePathEmpty, jsonPath);
                    continue;
                }

                string file = Resolve(baseDir, source.File);
                string ext = Path.GetExtension(file);
                bool isLad = file.EndsWith(LadExtension, StringComparison.OrdinalIgnoreCase);
                if (!AllowedSourceExts.Contains(ext) || (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) && !isLad))
                {
                    outcome.AddError("APPLY_SRC_EXT",
                        TextFormat.Format(CoreText.Apply_SourceExtensionUnsupported, ext, source.File),
                        jsonPath);
                    continue;
                }

                if (!File.Exists(file))
                {
                    outcome.AddError("APPLY_SRC_MISSING", TextFormat.Format(CoreText.Apply_SourceNotFound, file), jsonPath);
                    continue;
                }

                string kind;
                try
                {
                    kind = isLad
                        ? InspectLadSource(file, outcome, affectedBlocks)
                        : InspectSource(file, affectedBlocks, affectedTypes);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    // [WARNINGS AND CONSEQUENCES] Without the block names the protection guards cannot check anything.
                    outcome.AddError(isLad ? "APPLY_LAD_PARSE" : "APPLY_SRC_UNREADABLE",
                        TextFormat.Format(CoreText.Apply_SourceBlocksUnknown, file, ex.Message), jsonPath);
                    continue;
                }

                if (SourceKinds.IsDataBlockImport(source.Kind) && !string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    outcome.AddError("APPLY_SRC_EXT", TextFormat.Format(CoreText.Apply_XmlDbNotXml, source.File), jsonPath);
                    continue;
                }

                resolved.Add(new ResolvedSourceItem
                {
                    Kind = string.IsNullOrWhiteSpace(source.Kind) ? kind : source.Kind,
                    SourceName = Path.GetFileName(file),
                    AbsolutePath = file,
                    TargetGroup = source.TargetGroup,
                    KeepOnError = source.KeepOnError,
                    AfterTechnologyObjects = source.AfterTechnologyObjects
                });
            }
            return resolved.OrderBy(s => SourceKinds.OrderRank(s.Kind)).ToList();
        }

        internal static List<ResolvedTechnologyObjectSpec> ResolveTechnologyObjects(
            List<TechnologyObjectSpec> specs,
            string baseDir,
            ApplyPlanOutcome outcome,
            ISet<string> affectedBlocks)
        {
            const string jsonPath = "$.plc.technologyObjects";
            var resolved = new List<ResolvedTechnologyObjectSpec>();
            foreach (TechnologyObjectSpec spec in specs)
            {
                bool keepsExisting = string.Equals(spec.IfExists, "Skip", StringComparison.OrdinalIgnoreCase);
                if (!keepsExisting && !string.IsNullOrWhiteSpace(spec.Name))
                    affectedBlocks.Add(spec.Name.Trim());

                string xml = null;
                if (!string.IsNullOrWhiteSpace(spec.ImportXml))
                {
                    xml = Resolve(baseDir, spec.ImportXml);
                    if (!File.Exists(xml))
                    {
                        outcome.AddError("APPLY_TO_XML_MISSING", TextFormat.Format(CoreText.Apply_ToXmlNotFound, xml), jsonPath);
                    }
                    else
                    {
                        try
                        {
                            SourceNames names = SourceNameScanner.Scan(xml);
                            if (!keepsExisting) affectedBlocks.UnionWith(names.Blocks);
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                        {
                            outcome.AddError("APPLY_TO_XML_UNREADABLE",
                                TextFormat.Format(CoreText.Apply_ToUnknown, xml, ex.Message), jsonPath);
                        }
                    }
                }
                resolved.Add(new ResolvedTechnologyObjectSpec { Spec = spec, ImportXmlAbsolute = xml });
            }
            return resolved;
        }

        /// <summary>Returns the absolute path, treating a relative path as relative to the base directory.</summary>
        internal static string Resolve(string baseDir, string path) =>
            Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(baseDir, path));

        private static string InspectLadSource(string file, ApplyPlanOutcome outcome, ISet<string> affectedBlocks)
        {
            LadBlockSpec block = LadValidator.LoadFromFile(file);
            outcome.Diagnostics.AddRange(LadValidator.Validate(block, Path.GetFileName(file)));
            if (string.IsNullOrWhiteSpace(block.Name))
                throw new InvalidDataException(CoreText.Apply_BlockWithoutName);

            affectedBlocks.Add(block.Name.Trim());
            return string.Equals(block.BlockType, "OB", StringComparison.OrdinalIgnoreCase) ? "LadOb" : "Lad";
        }

        private static string InspectSource(string file, ISet<string> affectedBlocks, ISet<string> affectedTypes)
        {
            SourceNames names = SourceNameScanner.Scan(file);
            affectedBlocks.UnionWith(names.Blocks);
            affectedTypes.UnionWith(names.Types);
            string ext = Path.GetExtension(file);
            return string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase) ? "Xml" : ext.TrimStart('.');
        }
    }
}
