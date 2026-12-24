using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Siemens.Engineering;
using Siemens.Engineering.MC.Drives;
using TiaGen.Core.Export;
using TiaGen.Core.IO;

namespace TiaGen.Openness.Export
{
    /// <summary>File, naming and reflection helpers shared by the exporters.</summary>
    internal static class ExportHelpers
    {
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static string TryExportObjectToXml(
            object engObj,
            string rawTargetAbs,
            string deviceName,
            string scope,
            string itemLabel,
            ExportIndexReport index,
            out string writtenRawPath)
        {
            writtenRawPath = null;
            string targetFile = rawTargetAbs ?? Path.Combine(Path.GetTempPath(), $"tiagen-hmi-{Guid.NewGuid():N}.xml");

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(targetFile));
                if (File.Exists(targetFile)) File.Delete(targetFile);

                MethodInfo exportMethod = engObj.GetType().GetMethod("Export", new[] { typeof(FileInfo), typeof(ExportOptions) });
                if (exportMethod == null)
                    throw new NotSupportedException($"Object '{itemLabel}' ({engObj.GetType().Name}) does not expose Export(FileInfo, ExportOptions).");

                exportMethod.Invoke(engObj, new object[] { new FileInfo(targetFile), ExportOptions.WithDefaults });
                string content = File.ReadAllText(targetFile, Encoding.UTF8);

                if (rawTargetAbs != null)
                    writtenRawPath = targetFile;

                return content;
            }
            catch (TargetInvocationException tie)
            {
                index.Skipped.Add(new ExportSkippedItem
                {
                    Device = deviceName,
                    Scope = scope,
                    Item = itemLabel,
                    Reason = tie.InnerException?.Message ?? tie.Message
                });
                return null;
            }
            catch (Exception ex)
            {
                index.Skipped.Add(new ExportSkippedItem
                {
                    Device = deviceName,
                    Scope = scope,
                    Item = itemLabel,
                    Reason = ex.Message
                });
                return null;
            }
            finally
            {
                if (rawTargetAbs == null && File.Exists(targetFile))
                {
                    try { File.Delete(targetFile); } catch { }
                }
            }
        }

        public static object SanitizeDriveValue(object val)
        {
            if (val == null) return null;
            if (val is string || val is bool || val is byte || val is sbyte ||
                val is short || val is ushort || val is int || val is uint ||
                val is long || val is ulong || val is float || val is double || val is decimal)
                return val;

            if (val is DriveParameter dp)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(dp.Name)) return dp.Name;
                    return "p" + dp.Number;
                }
                catch { return dp.ToString(); }
            }

            if (val is Enum) return val.ToString();

            if (val is IEngineeringObject engObj)
                return GetPropString(engObj, "Name") ?? engObj.ToString();

            if (val is IEnumerable en)
            {
                var items = new List<object>();
                foreach (object item in en)
                    items.Add(SanitizeDriveValue(item));
                return items;
            }

            return val.ToString();
        }

        public static string GetPropString(object obj, string propName)
        {
            return obj?.GetType().GetProperty(propName)?.GetValue(obj, null)?.ToString();
        }

        public static void WriteJson(string path, object payload)
        {
            AtomicFile.WriteAllText(path, JsonConvert.SerializeObject(payload, JsonSettings) + "\n");
        }

        /// <summary>Exports next to the target and then replaces it, so a failed export keeps the older file.</summary>
        public static void ExportReplacing(string file, Action<FileInfo> export)
        {
            string temporary = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(Path.GetRandomFileName()) + ".xml");
            try
            {
                export(new FileInfo(temporary));
                if (File.Exists(file)) File.Delete(file);
                File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public static string SanitizeRelPath(string slashPath)
        {
            var segs = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(SanitizeSegment);
            return string.Join("/", segs);
        }

        public static string SanitizeSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Unnamed";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
