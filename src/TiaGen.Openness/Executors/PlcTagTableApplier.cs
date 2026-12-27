using System.Collections.Generic;
using System.Globalization;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Tags;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Creates tag tables, tags and user constants; entries with the same name are replaced.</summary>
    internal static class PlcTagTableApplier
    {
        public static void Apply(Project project, PlcSoftware plc, List<TagTableSpec> tables, List<DiagnosticIssue> warnings)
        {
            foreach (TagTableSpec spec in tables ?? new List<TagTableSpec>())
            {
                PlcTagTable table = plc.TagTableGroup.TagTables.Find(spec.Name)
                    ?? plc.TagTableGroup.TagTables.Create(spec.Name);

                foreach (TagSpec tag in spec.Tags ?? new List<TagSpec>())
                {
                    table.Tags.Find(tag.Name)?.Delete();
                    PlcTag created = table.Tags.Create(tag.Name, tag.DataType, tag.Address ?? string.Empty);
                    ApplyComment(project, created.Comment, tag, warnings);
                }

                foreach (UserConstantSpec constant in spec.Constants ?? new List<UserConstantSpec>())
                {
                    table.UserConstants.Find(constant.Name)?.Delete();
                    PlcUserConstant created = table.UserConstants.Create(constant.Name);
                    if (!string.IsNullOrWhiteSpace(constant.DataType)) created.SetAttribute("DataTypeName", constant.DataType);
                    if (constant.Value != null) created.SetAttribute("Value", constant.Value);
                }
            }
        }

        private static void ApplyComment(Project project, MultilingualText target, TagSpec tag, List<DiagnosticIssue> warnings)
        {
            if (target == null || tag.Comment == null) return;

            foreach (KeyValuePair<string, string> text in tag.Comment)
            {
                Language language = project.LanguageSettings.Languages.Find(CultureInfo.GetCultureInfo(text.Key));
                MultilingualTextItem item = language == null ? null : target.Items.Find(language);
                if (item != null)
                    item.Text = text.Value;
                else
                    warnings.AddWarning("PLC_COMMENT_LANGUAGE_INACTIVE",
                        TextFormat.Format(OpennessText.Block_TagCommentLanguageInactive, tag.Name, text.Key));
            }
        }
    }
}
