using System;
using System.Linq;
using System.Reflection;
using System.Security;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Sets the password of the S7-1500 CPU display.</summary>
    internal static class DisplayPasswordConfigurator
    {
        public static void Apply(DeviceItem item, DisplayProtection displayProtection, SecureString password)
        {
            EnableDisplayAuthentication(item, displayProtection);

            try
            {
                displayProtection.SetPassword(password);
            }
            catch (Exception ex)
            {
                string serviceMembers = string.Join(", ",
                    displayProtection.GetType()
                        .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                        .Select(m => $"{m.MemberType}:{m.Name}"));

                var itemAttrs = item.GetAttributeInfos()
                    .Select(a => $"{a.Name}({a.AccessMode})")
                    .Where(n =>
                        n.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Pass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Prot", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();

                throw new InvalidOperationException(
                    TextFormat.Format(OpennessText.Hardware_DisplayPasswordFailed,
                        item.Name, ex.Message, serviceMembers, string.Join(", ", itemAttrs)),
                    ex);
            }
        }

        private static void EnableDisplayAuthentication(DeviceItem item, DisplayProtection displayProtection)
        {
            foreach (PropertyInfo prop in displayProtection.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.CanWrite && prop.PropertyType == typeof(bool) &&
                    (prop.Name.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Protect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Enable", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    prop.SetValue(displayProtection, true);
                    return;
                }
            }

            foreach (MethodInfo method in displayProtection.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetParameters().Length == 0 &&
                    method.Name.IndexOf("Enable", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    method.Invoke(displayProtection, null);
                    return;
                }
            }

            if (displayProtection is IEngineeringObject serviceObj && TryEnableDisplayAttribute(serviceObj, requireDisplayPrefix: false))
            {
                return;
            }

            TryEnableDisplayAttribute(item, requireDisplayPrefix: true);
        }

        private static bool TryEnableDisplayAttribute(IEngineeringObject obj, bool requireDisplayPrefix)
        {
            foreach (EngineeringAttributeInfo attr in obj.GetAttributeInfos())
            {
                if (attr.AccessMode == EngineeringAttributeAccessMode.Read) continue;

                string name = attr.Name ?? string.Empty;
                bool looksLikeAuthOrProt =
                    name.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Protect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!looksLikeAuthOrProt) continue;

                bool hasDisplayPrefix = name.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0;
                if (requireDisplayPrefix && !hasDisplayPrefix &&
                    !string.Equals(name, "IsAuthenticationEnabled", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(name, "AuthenticationEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    object currentVal = obj.GetAttribute(name);
                    if (currentVal is bool b)
                    {
                        if (!b) obj.SetAttribute(name, true);
                        return true;
                    }
                }
                catch
                {
                    // [ERROR HANDLING AND EDGE CASES] Skip non-boolean or read-restricted attributes and continue probing
                }
            }

            return false;
        }
    }
}
