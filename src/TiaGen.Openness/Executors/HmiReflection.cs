using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Siemens.Engineering;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>Late-bound access to HMI objects, whose types differ between WinCC Comfort/Advanced and Unified.</summary>
    internal static class HmiReflection
    {
        /// <returns>The value, or null when the object or the property does not exist.</returns>
        public static object GetProperty(object target, string name)
        {
            PropertyInfo property = target?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return property == null ? null : Unwrap(() => property.GetValue(target, null));
        }

        public static object Find(object collection, string name)
        {
            MethodInfo find = collection?.GetType().GetMethod("Find", new[] { typeof(string) });
            return find == null || string.IsNullOrWhiteSpace(name) ? null : Invoke(find, collection, name);
        }

        /// <summary>The existing item with this name, or a new one.</summary>
        public static object FindOrCreate(object collection, string name, string notCreatedFormat)
        {
            object existing = Find(collection, name);
            if (existing != null) return existing;

            MethodInfo create = collection.GetType().GetMethod("Create", new[] { typeof(string) });
            return (create == null ? null : Invoke(create, collection, name))
                ?? throw new InvalidOperationException(TextFormat.Format(notCreatedFormat, name));
        }

        public static void ImportXml(object collection, string xmlFile)
        {
            MethodInfo import = collection.GetType().GetMethod("Import", new[] { typeof(FileInfo), typeof(ImportOptions) })
                ?? throw new NotSupportedException(TextFormat.Format(OpennessText.Hmi_NoImport, collection.GetType().Name));
            Invoke(import, collection, new FileInfo(xmlFile), ImportOptions.Override);
        }

        /// <summary>Sets a property or, when there is none, an attribute. Empty values are ignored, failures become warnings.</summary>
        public static void SetOrWarn(object target, string name, object value, string owner, List<DiagnosticIssue> warnings)
        {
            if (value == null || (value is string text && string.IsNullOrWhiteSpace(text))) return;

            PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property != null && property.CanWrite)
            {
                try
                {
                    property.SetValue(target, value, null);
                    return;
                }
                catch (Exception ex) when (!(ex.InnerException is NonRecoverableException))
                {
                    // [ERROR HANDLING AND EDGE CASES] The attribute may still accept the value, for example for enumerations given as text.
                }
            }

            if (EngineeringAttributes.TrySet(target as IEngineeringObject, name, value, out string error)) return;
            warnings.AddWarning("HMI_VALUE_NOT_SET", TextFormat.Format(OpennessText.Object_AttributeNotSet, owner, name, value, error));
        }

        /// <summary>Calls a method and throws the exception of TIA Portal instead of the reflection wrapper.</summary>
        public static object Invoke(MethodInfo method, object target, params object[] arguments)
        {
            return Unwrap(() => method.Invoke(target, arguments));
        }

        private static object Unwrap(Func<object> call)
        {
            try
            {
                return call();
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }
}
