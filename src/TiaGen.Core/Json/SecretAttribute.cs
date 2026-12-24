using System;

namespace TiaGen.Core.Json
{
    /// <summary>Marks a string property that must never appear in plan.json, console output or MCP answers.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class SecretAttribute : Attribute
    {
    }
}
