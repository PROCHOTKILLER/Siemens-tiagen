using System;
using System.Globalization;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Hardware
{
    /// <summary>Converts a manifest (JSON) value to the type of the current attribute value.</summary>
    public static class AttributeValueConverter
    {
        /// <param name="value">bool, integer, floating point number or string.</param>
        /// <param name="targetType">Type of the current value; null keeps the value as it is.</param>
        /// <param name="converted">The value to write.</param>
        /// <param name="error">Why the value cannot be written.</param>
        public static bool TryConvert(object value, Type targetType, out object converted, out string error)
        {
            converted = null;
            error = null;
            if (value == null)
            {
                error = CoreText.Hw_ValueNull;
                return false;
            }

            Type type = targetType == null ? value.GetType() : Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (type.IsInstanceOfType(value))
            {
                converted = value;
                return true;
            }

            var text = value as string;
            var culture = CultureInfo.InvariantCulture;
            try
            {
                if (type.IsEnum)
                {
                    object parsed = text != null
                        ? Enum.Parse(type, text, ignoreCase: true)
                        : Enum.ToObject(type, ToInteger(value));
                    if (!Enum.IsDefined(type, parsed) && !type.IsDefined(typeof(FlagsAttribute), false))
                    {
                        error = TextFormat.Format(CoreText.Hw_NotEnumValue, value, type.Name);
                        return false;
                    }
                    converted = parsed;
                }
                else if (type == typeof(bool) && text != null)
                {
                    converted = bool.Parse(text);
                }
                else if (type == typeof(string))
                {
                    converted = Convert.ToString(value, culture);
                }
                else if (IsInteger(type))
                {
                    converted = Convert.ChangeType(ToInteger(value), type, culture);
                }
                else if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
                {
                    if (value is bool) throw new InvalidCastException();
                    converted = Convert.ChangeType(value, type, culture);
                    if (converted is float single && float.IsInfinity(single)) throw new OverflowException();
                }
                else
                {
                    error = TextFormat.Format(CoreText.Hw_CannotConvert, value, type.Name);
                    return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException ||
                                       ex is OverflowException || ex is ArgumentException)
            {
                converted = null;
                error = TextFormat.Format(CoreText.Hw_CannotConvert, value, type.Name);
                return false;
            }
        }

        private static bool IsInteger(Type type)
        {
            var code = Type.GetTypeCode(type);
            return code >= TypeCode.SByte && code <= TypeCode.UInt64;
        }

        /// <summary>Rejects booleans and fractions, which Convert would silently turn into integers.</summary>
        private static object ToInteger(object value)
        {
            var culture = CultureInfo.InvariantCulture;
            if (value is bool) throw new InvalidCastException();
            if (value is string text)
                return decimal.Parse(text, NumberStyles.Integer, culture);
            if (value is double || value is float || value is decimal)
            {
                decimal number = Convert.ToDecimal(value, culture);
                if (decimal.Truncate(number) != number) throw new InvalidCastException();
                return number;
            }
            return value;
        }
    }
}
