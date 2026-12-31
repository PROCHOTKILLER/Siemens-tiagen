using System;
using System.Collections.Generic;
using System.Reflection;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Deletes the screens and popup screens named in a patch.</summary>
    internal static class HmiItemDeleter
    {
        public static void DeleteScreens(object hmi, List<string> names, string device, List<string> actions, List<DiagnosticIssue> warnings)
        {
            Delete(hmi, "Screen", names, device, OpennessText.Apply_ScreenDeleted, OpennessText.Apply_ScreenToDeleteNotFound, actions, warnings);
        }

        public static void DeletePopups(object hmi, List<string> names, string device, List<string> actions, List<DiagnosticIssue> warnings)
        {
            Delete(hmi, "Popup", names, device, OpennessText.Apply_PopupDeleted, OpennessText.Apply_PopupToDeleteNotFound, actions, warnings);
        }

        private static void Delete(
            object hmi, string kind, List<string> names, string device, string deletedFormat, string notFoundFormat,
            List<string> actions, List<DiagnosticIssue> warnings)
        {
            foreach (string name in names)
            {
                object item = HmiCollections.FindItem(hmi, kind, name, HmiSoftwareExecutor.IsUnifiedHmi(hmi));
                if (item == null)
                {
                    warnings.AddWarning("APPLY_DELETE_NOT_FOUND", TextFormat.Format(notFoundFormat, name, device));
                    continue;
                }

                // [WARNINGS AND CONSEQUENCES] The V17 manual documents deleting screens and templates, but not popup screens.
                MethodInfo delete = item.GetType().GetMethod("Delete", Type.EmptyTypes)
                    ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_ItemCannotBeDeleted, name, item.GetType().Name));
                HmiReflection.Invoke(delete, item);
                actions.Add(TextFormat.Format(deletedFormat, name, device));
            }
        }
    }
}
