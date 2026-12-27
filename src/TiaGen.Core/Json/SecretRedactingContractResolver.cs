using System;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace TiaGen.Core.Json
{
    /// <summary>
    /// Writes property names in camelCase and replaces the value of every property marked with
    /// <see cref="SecretAttribute"/>.
    /// </summary>
    public sealed class SecretRedactingContractResolver : DefaultContractResolver
    {
        public const string Mask = "***";

        /// <summary>Shared instance: the resolver caches its contracts.</summary>
        public static readonly SecretRedactingContractResolver Instance = new SecretRedactingContractResolver();

        private SecretRedactingContractResolver()
        {
            // [WARNINGS AND CONSEQUENCES] Dictionary keys stay as they are: they hold names from TIA Portal, such as
            // device attributes and interface sections, and an export must be usable as input again.
            NamingStrategy = new CamelCaseNamingStrategy();
        }

        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            JsonProperty property = base.CreateProperty(member, memberSerialization);
            if (member.IsDefined(typeof(SecretAttribute), inherit: true))
                property.ValueProvider = new MaskingValueProvider(property.ValueProvider);
            return property;
        }

        private sealed class MaskingValueProvider : IValueProvider
        {
            private readonly IValueProvider _inner;

            public MaskingValueProvider(IValueProvider inner)
            {
                _inner = inner;
            }

            public object GetValue(object target)
            {
                object value = _inner.GetValue(target);
                return value == null || Equals(value, string.Empty) ? value : Mask;
            }

            public void SetValue(object target, object value) =>
                throw new NotSupportedException("The redacting resolver is for writing only.");
        }
    }
}
