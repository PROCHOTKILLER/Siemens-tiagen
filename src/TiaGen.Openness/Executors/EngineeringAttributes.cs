using System;
using System.Collections.Generic;
using Siemens.Engineering;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Writes object attributes that not every device or TIA Portal version offers.</summary>
    internal static class EngineeringAttributes
    {
        /// <param name="error">Why TIA Portal refused the value; null on success.</param>
        public static bool TrySet(IEngineeringObject target, string name, object value, out string error)
        {
            error = null;
            if (target == null)
            {
                error = OpennessText.Object_DoesNotExist;
                return false;
            }

            try
            {
                target.SetAttribute(name, value);
                return true;
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                error = ex.Message;
                return false;
            }
        }

        public static void SetOrWarn(
            IEngineeringObject target, string name, object value, string owner, List<DiagnosticIssue> warnings)
        {
            if (!TrySet(target, name, value, out string error))
                WarnNotSet(name, value, owner, error, warnings);
        }

        public static void WarnNotSet(
            string name, object value, string owner, string error, List<DiagnosticIssue> warnings)
        {
            warnings.AddWarning("ATTRIBUTE_NOT_SET", TextFormat.Format(OpennessText.Object_AttributeNotSet, owner, name, value, error));
        }
    }
}
