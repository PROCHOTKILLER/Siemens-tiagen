using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Hmi
{
    /// <summary>Events and system function lists of screen items.</summary>
    internal static class HmiEventBuilder
    {
        public static void AddEvents(XElement parentObjectList, List<HmiEventSpec> events, Func<string> allocId)
        {
            if (events == null || events.Count == 0) return;

            foreach (var ev in events)
            {
                if (ev == null || ev.Actions == null || ev.Actions.Count == 0) continue;

                string evName = string.IsNullOrWhiteSpace(ev.Event) ? "Click" : ev.Event.Trim();
                var entriesEl = new XElement("ObjectList");

                foreach (var act in ev.Actions)
                {
                    XElement entry = BuildFunctionListEntry(act, allocId);
                    if (entry != null) entriesEl.Add(entry);
                }

                if (!entriesEl.HasElements) continue;

                parentObjectList.Add(new XElement("Hmi.Event.Event",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "Events"),
                    new XElement("AttributeList",
                        new XElement("Name", evName)),
                    new XElement("ObjectList",
                        new XElement("Hmi.Event.FunctionListEventHandler",
                            new XAttribute("ID", allocId()),
                            new XAttribute("CompositionName", "EventHandler"),
                            entriesEl))));
            }
        }

        private static XElement BuildFunctionListEntry(HmiActionSpec act, Func<string> allocId)
        {
            if (act == null || string.IsNullOrWhiteSpace(act.Function)) return null;

            string fn = act.Function.Trim();
            var paramList = new XElement("ObjectList");
            string tiaFuncName;

            switch (fn.ToLowerInvariant())
            {
                case "activatescreen":
                    tiaFuncName = "ActivateScreen";
                    paramList.Add(BuildLinkParam("Screen name", act.Target, allocId));
                    paramList.Add(BuildIntParam("Object number", act.ObjectNumber, allocId));
                    break;

                case "showpopupscreen":
                case "closepopup":
                {
                    tiaFuncName = "ShowPopupScreen";
                    bool isCloseSelf = string.Equals(fn, "closepopup", StringComparison.OrdinalIgnoreCase) &&
                                       (string.IsNullOrWhiteSpace(act.Target) || string.Equals(act.Target, "self", StringComparison.OrdinalIgnoreCase));
                    bool isTargetSelf = string.Equals(act.Target, "self", StringComparison.OrdinalIgnoreCase);

                    if (isCloseSelf || isTargetSelf)
                    {
                        paramList.Add(new XElement("Hmi.Event.FunctionListEntryParameter",
                            new XAttribute("ID", allocId()),
                            new XAttribute("CompositionName", "Parameters"),
                            new XElement("AttributeList", new XElement("Name", "Name of the screen")),
                            new XElement("LinkList", new XElement("Value", new XAttribute("TargetID", "#0")))));
                    }
                    else
                    {
                        paramList.Add(BuildLinkParam("Name of the screen", act.Target, allocId));
                    }

                    int mode = act.DisplayMode ?? (string.Equals(fn, "closepopup", StringComparison.OrdinalIgnoreCase) ? 0 : -1);
                    int anim = mode == 0 ? -1 : 1;
                    paramList.Add(BuildIntParam("X coordinate", act.X, allocId));
                    paramList.Add(BuildIntParam("Y coordinate", act.Y, allocId));
                    paramList.Add(BuildIntParam("Display mode", mode, allocId));
                    paramList.Add(BuildIntParam("Animation", anim, allocId));
                    paramList.Add(BuildIntParam("Animation speed", 1, allocId));
                    break;
                }

                case "setbit":
                    tiaFuncName = "SetBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "resetbit":
                    tiaFuncName = "ResetBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "invertbit":
                    tiaFuncName = "InvertBit";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    break;

                case "settag":
                    tiaFuncName = "SetTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "0", allocId));
                    break;

                case "increasetag":
                    tiaFuncName = "IncreaseTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "1", allocId));
                    break;

                case "decreasetag":
                    tiaFuncName = "DecreaseTag";
                    paramList.Add(BuildLinkParam("Tag", act.Target, allocId));
                    paramList.Add(BuildTypedValueParam("Value", act.Value ?? "1", allocId));
                    break;

                default:
                    throw new ArgumentException(
                        $"Unsupported HMI event action function '{act.Function}'. Allowed: ActivateScreen, ShowPopupScreen, ClosePopup, SetBit, ResetBit, InvertBit, SetTag, IncreaseTag, DecreaseTag.");
            }

            return new XElement("Hmi.Event.FunctionListEntry",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "FunctionListEntries"),
                new XElement("AttributeList",
                    new XElement("Name", tiaFuncName),
                    new XElement("Type", "SystemFunction")),
                paramList);
        }

        private static XElement BuildLinkParam(string paramName, string linkTargetName, Func<string> allocId)
        {
            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName)),
                new XElement("LinkList",
                    new XElement("Value",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", (linkTargetName ?? string.Empty).Trim()))));
        }

        private static XElement BuildIntParam(string paramName, int value, Func<string> allocId)
        {
            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName),
                    new XElement("Value",
                        new XAttribute("Type", "System.Int32"),
                        value.ToString(CultureInfo.InvariantCulture))));
        }

        private static XElement BuildTypedValueParam(string paramName, string rawValue, Func<string> allocId)
        {
            string val = (rawValue ?? "0").Trim();
            // WinCC exports every numeric value as System.Double, whole numbers included.
            string clrType = double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                ? "System.Double"
                : "System.String";

            return new XElement("Hmi.Event.FunctionListEntryParameter",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Parameters"),
                new XElement("AttributeList",
                    new XElement("Name", paramName),
                    new XElement("Value",
                        new XAttribute("Type", clrType),
                        val)));
        }
    }
}
