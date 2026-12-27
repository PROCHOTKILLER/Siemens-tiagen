using System;
using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Apply;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Stops a change of know-how protected or safety objects unless it was explicitly allowed.</summary>
    internal static class BlockProtectionGuard
    {
        private const string KnowHowAttribute = "IsKnowHowProtected";

        public static void Check(PlcSoftware plc, ResolvedApplyPlan plan, bool allowProtected, bool allowSafety)
        {
            foreach (string typeName in plan.AffectedTypeNames ?? new List<string>())
            {
                PlcType type = plc.TypeGroup == null ? null : PlcObjectFinder.FindType(plc.TypeGroup, typeName);
                if (type != null && !allowProtected)
                    CheckType(type);
            }

            foreach (string blockName in plan.AffectedBlockNames ?? new List<string>())
            {
                foreach (PlcBlock block in PlcObjectFinder.FindAffected(plc, blockName))
                    CheckBlock(block, allowProtected, allowSafety);
            }
        }

        private static void CheckBlock(PlcBlock block, bool allowProtected, bool allowSafety)
        {
            if (block.IsKnowHowProtected && !allowProtected)
            {
                throw new ToolException("GUARD_KNOW_HOW",
                    TextFormat.Format(OpennessText.Block_GuardKnowHow, block.Name));
            }

            string language = block.ProgrammingLanguage.ToString();
            if (ApplyPatchPlanner.IsSafetyProgrammingLanguage(language) && !allowSafety)
            {
                throw new ToolException("GUARD_SAFETY",
                    TextFormat.Format(OpennessText.Block_GuardSafety, block.Name, language));
            }
        }

        private static void CheckType(PlcType type)
        {
            bool? isProtected = ReadKnowHowProtection(type);
            if (isProtected == false) return;

            throw new ToolException("GUARD_KNOW_HOW", isProtected == true
                ? TextFormat.Format(OpennessText.Block_GuardKnowHowType, type.Name)
                : TextFormat.Format(OpennessText.Block_GuardTypeProtectionUnreadable, type.Name));
        }

        // [ERROR HANDLING AND EDGE CASES] Not every supported TIA version exposes the property on types, so it is read by reflection and then as an attribute.
        private static bool? ReadKnowHowProtection(PlcType type)
        {
            if (type.GetType().GetProperty(KnowHowAttribute)?.GetValue(type, null) is bool byProperty)
                return byProperty;
            try
            {
                return ((IEngineeringObject)type).GetAttribute(KnowHowAttribute) as bool?;
            }
            catch (EngineeringException)
            {
                return null;
            }
        }
    }
}
