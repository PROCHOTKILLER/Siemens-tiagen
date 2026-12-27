using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Apply
{
    /// <summary>Parses the short forms of '--tag' and '--set-start-value'.</summary>
    public static class CliPatchArguments
    {
        private const string DefaultTagTable = "Default tag table";

        public static bool TryParseTag(string raw, out string tableName, out TagSpec tag, out string error)
        {
            tableName = DefaultTagTable;
            tag = null;
            error = null;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = CoreText.Apply_TagEmpty;
                return false;
            }

            string[] parts = raw.Split(':');
            if (parts.Length != 3 && parts.Length != 4)
            {
                error = TextFormat.Format(CoreText.Apply_TagSyntax, raw);
                return false;
            }

            int first = parts.Length - 3;
            if (first == 1) tableName = parts[0].Trim();
            tag = new TagSpec
            {
                Name = parts[first].Trim(),
                DataType = parts[first + 1].Trim(),
                Address = parts[first + 2].Trim()
            };

            if (tableName.Length == 0 || tag.Name.Length == 0 || tag.DataType.Length == 0 || tag.Address.Length == 0)
            {
                error = TextFormat.Format(CoreText.Apply_TagIncomplete, raw);
                return false;
            }
            return true;
        }

        public static bool TryParseStartValue(string raw, out StartValueOverrideSpec spec, out string error)
        {
            spec = null;
            error = null;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = CoreText.Apply_StartValueEmpty;
                return false;
            }

            int equals = raw.IndexOf('=');
            if (equals <= 0)
            {
                error = TextFormat.Format(CoreText.Apply_StartValueSyntax, raw);
                return false;
            }

            string target = raw.Substring(0, equals).Trim();
            int dot = target.IndexOf('.');
            if (dot <= 0 || dot == target.Length - 1)
            {
                error = TextFormat.Format(CoreText.Apply_StartValuePath, target);
                return false;
            }

            spec = new StartValueOverrideSpec
            {
                DbName = target.Substring(0, dot).Trim(),
                MemberPath = target.Substring(dot + 1).Trim(),
                Value = raw.Substring(equals + 1).Trim()
            };
            return true;
        }
    }
}
