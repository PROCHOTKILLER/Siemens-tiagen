using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Scope 'graphics' of the export: graphics/&lt;name&gt;.xml with the picture files next to it.</summary>
    internal static class GraphicsScopeExporter
    {
        public static void Export(Project project, string outputDirectory, ExportIndexReport index, ToolResult result)
        {
            string directory = Path.Combine(outputDirectory, "graphics");
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var graphic in project.Graphics)
            {
                string name = null;
                try
                {
                    name = graphic.Name;
                    string safe = SanitizeSegment(name);
                    string fileName = safe;
                    for (int i = 2; !used.Add(fileName); i++)
                        fileName = $"{safe}_{i}";

                    Directory.CreateDirectory(directory);
                    string file = Path.Combine(directory, fileName + ".xml");
                    if (File.Exists(file)) File.Delete(file);

                    // [INTENT AND RATIONALE] The XML refers to the picture files by relative path, so it is written in place.
                    graphic.Export(new FileInfo(file), ExportOptions.WithDefaults);

                    index.GraphicsFiles.Add($"graphics/{fileName}.xml");
                    index.Stats.ExportedGraphics++;
                    result.Artifacts.Add(file);
                }
                catch (Exception ex) when (!(ex is NonRecoverableException))
                {
                    index.Skipped.Add(new ExportSkippedItem
                    {
                        Device = project.Name,
                        Scope = "graphics",
                        Item = name ?? "graphic",
                        Reason = ex.Message
                    });
                }
            }
        }
    }
}
