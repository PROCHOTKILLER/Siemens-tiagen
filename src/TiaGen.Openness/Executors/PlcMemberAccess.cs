using System;
using System.Globalization;
using Siemens.Engineering.SW.Blocks.Interface;

namespace TiaGen.Openness.Executors
{
    /// <summary>Finds interface members by a dot separated path and formats their start values.</summary>
    internal static class PlcMemberAccess
    {
        /// <returns>The member, or null when the path does not exist.</returns>
        public static Member Find(MemberComposition root, string path)
        {
            if (root == null || string.IsNullOrWhiteSpace(path)) return null;

            Member direct = root.Find(path);
            if (direct != null) return direct;

            if (!path.StartsWith("Static.", StringComparison.OrdinalIgnoreCase))
            {
                Member underStatic = root.Find("Static." + path);
                if (underStatic != null) return underStatic;
            }

            MemberComposition level = root;
            Member current = null;
            foreach (string part in path.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
            {
                current = level?.Find(part);
                if (current == null) return null;
                level = SubMembers(current);
            }
            return current;
        }

        public static string FormatStartValue(object value)
        {
            if (value == null) return string.Empty;
            if (value is bool b) return b ? "TRUE" : "FALSE";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        // [ERROR HANDLING AND EDGE CASES] The property has different names in the supported TIA Portal versions.
        private static MemberComposition SubMembers(Member member)
        {
            Type type = member.GetType();
            return (type.GetProperty("Members") ?? type.GetProperty("SubMembers"))?.GetValue(member, null) as MemberComposition;
        }
    }
}
