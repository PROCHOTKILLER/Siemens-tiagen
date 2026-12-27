using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Sets the CPU access level, the master secret for confidential configuration data and the display password.
    /// Settings requested in the manifest are applied, reported as a warning, or fail the build; never skipped silently.
    /// </summary>
    internal static class PlcSecurityConfigurator
    {
        public static void Configure(Device device, DeviceSecuritySpec security, List<DiagnosticIssue> warnings)
        {
            bool displayFound = false;
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                PlcAccessLevelProvider access = item.GetService<PlcAccessLevelProvider>();
                if (access != null) ConfigureAccessLevel(device, item, access, security, warnings);

                PlcMasterSecretConfigurator masterSecret = item.GetService<PlcMasterSecretConfigurator>();
                if (masterSecret != null && security != null) ConfigureMasterSecret(device, masterSecret, security, warnings);

                if (string.IsNullOrWhiteSpace(security?.DisplayPassword)) continue;
                DisplayProtection display = item.GetService<DisplayProtection>();
                if (display == null) continue;
                DisplayPasswordConfigurator.Apply(item, display, ToSecureString(security.DisplayPassword));
                displayFound = true;
            }

            if (!string.IsNullOrWhiteSpace(security?.DisplayPassword) && !displayFound)
            {
                warnings.AddWarning("PLC_DISPLAY_PASSWORD_NOT_SET",
                    TextFormat.Format(OpennessText.Security_NoDisplayProtection, device.Name));
            }
        }

        private static void ConfigureAccessLevel(
            Device device, DeviceItem item, PlcAccessLevelProvider provider, DeviceSecuritySpec security, List<DiagnosticIssue> warnings)
        {
            string levelName = string.IsNullOrWhiteSpace(security?.AccessLevel) ? "FullAccess" : security.AccessLevel;
            if (!Enum.TryParse(levelName, ignoreCase: true, out PlcProtectionAccessLevel level) || level == PlcProtectionAccessLevel.None)
                throw new InvalidOperationException(TextFormat.Format(OpennessText.Security_UnknownAccessLevel, device.Name, levelName));

            bool hasFullAccessPassword = !string.IsNullOrWhiteSpace(security?.FullAccessPassword);
            if (security?.EnableLegacyAccessControl == true || hasFullAccessPassword)
                EnableLegacyAccessControl(device, item, provider, warnings);

            try
            {
                provider.PlcProtectionAccessLevel = level;
                SetAccessPasswords(provider, level, security);
            }
            catch (Exception ex) when (security == null || (level == PlcProtectionAccessLevel.FullAccess && !hasFullAccessPassword))
            {
                // [ERROR HANDLING AND EDGE CASES] CPUs with user management (TIA V19 and newer) may refuse the legacy access level. Without a
                // requested protection that is harmless, so the build goes on.
                if (security != null)
                {
                    warnings.AddWarning("PLC_ACCESS_LEVEL_NOT_SET",
                        TextFormat.Format(OpennessText.Security_AccessLevelRefused, device.Name, level, ex.Message));
                }
            }
        }

        private static void SetAccessPasswords(PlcAccessLevelProvider provider, PlcProtectionAccessLevel level, DeviceSecuritySpec security)
        {
            bool noAccess = level == PlcProtectionAccessLevel.NoAccess;
            bool hmiOnly = level == PlcProtectionAccessLevel.HMIAccess;
            bool full = level == PlcProtectionAccessLevel.FullAccess || level == PlcProtectionAccessLevel.FullAccessIncludingFailsafe;

            if (!full) SetPassword(provider, PlcProtectionAccessLevel.FullAccess, security?.FullAccessPassword);
            if (hmiOnly || noAccess) SetPassword(provider, PlcProtectionAccessLevel.ReadAccess, security?.ReadAccessPassword);
            if (noAccess) SetPassword(provider, PlcProtectionAccessLevel.HMIAccess, security?.HmiAccessPassword);
        }

        private static void SetPassword(PlcAccessLevelProvider provider, PlcProtectionAccessLevel level, string password)
        {
            if (!string.IsNullOrWhiteSpace(password)) provider.SetPassword(level, ToSecureString(password));
        }

        // [ERROR HANDLING AND EDGE CASES] S7-1500 from FW V3.1 and S7-1200 from FW V4.7 accept password based access levels only after legacy
        // access control is switched on. The attribute name differs between versions, so it is searched for.
        private static void EnableLegacyAccessControl(
            Device device, DeviceItem item, PlcAccessLevelProvider provider, List<DiagnosticIssue> warnings)
        {
            var errors = new List<string>();
            foreach (IEngineeringObject target in new object[] { provider, item }.OfType<IEngineeringObject>())
            {
                try
                {
                    string name = target.GetAttributeInfos()
                        .Where(a => a.AccessMode != EngineeringAttributeAccessMode.Read)
                        .Select(a => a.Name ?? string.Empty)
                        .FirstOrDefault(n => Contains(n, "Legacy") && Contains(n, "Access") && target.GetAttribute(n) is bool);
                    if (name == null) continue;

                    if (!(bool)target.GetAttribute(name)) target.SetAttribute(name, true);
                    return;
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (errors.Count > 0)
            {
                warnings.AddWarning("PLC_LEGACY_ACCESS_NOT_ENABLED",
                    TextFormat.Format(OpennessText.Security_LegacyAccessNotEnabled, device.Name, string.Join(" ", errors.Distinct())));
            }
        }

        private static void ConfigureMasterSecret(
            Device device, PlcMasterSecretConfigurator configurator, DeviceSecuritySpec security, List<DiagnosticIssue> warnings)
        {
            string mode = string.IsNullOrWhiteSpace(security.MasterSecretMode) ? "Skip" : security.MasterSecretMode;
            bool hasPassword = !string.IsNullOrWhiteSpace(security.MasterSecretPassword);
            MasterSecretConfiguration current = configurator.MasterSecretConfiguration;

            switch (mode.Trim().ToLowerInvariant())
            {
                case "skip":
                    return;

                case "protect":
                    if (!hasPassword)
                        throw new InvalidOperationException(TextFormat.Format(OpennessText.Security_MasterSecretNeedsPassword, device.Name));
                    if (current != MasterSecretConfiguration.WithPassword)
                        configurator.Protect(ToSecureString(security.MasterSecretPassword));
                    else
                        warnings.AddWarning("PLC_MASTER_SECRET_KEPT", TextFormat.Format(OpennessText.Security_MasterSecretAlreadySet, device.Name));
                    return;

                case "unprotect":
                    if (current == MasterSecretConfiguration.WithoutPassword)
                        configurator.Unprotect();
                    else if (current == MasterSecretConfiguration.WithPassword && hasPassword)
                        configurator.Unprotect(ToSecureString(security.MasterSecretPassword));
                    else if (current == MasterSecretConfiguration.WithPassword)
                        warnings.AddWarning("PLC_MASTER_SECRET_KEPT", TextFormat.Format(OpennessText.Security_UnprotectNeedsPassword, device.Name));
                    return;

                default:
                    throw new InvalidOperationException(TextFormat.Format(OpennessText.Security_UnknownMasterSecretMode, device.Name, security.MasterSecretMode));
            }
        }

        private static bool Contains(string text, string part)
        {
            return text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static SecureString ToSecureString(string value)
        {
            var secure = new SecureString();
            foreach (char c in value) secure.AppendChar(c);
            secure.MakeReadOnly();
            return secure;
        }
    }
}
