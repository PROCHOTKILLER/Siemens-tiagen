using System;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Hmi
{
    /// <summary>Tag connection and appearance animation of a screen item.</summary>
    internal static class HmiDynamicsBuilder
    {
        public static void AddProcessValueTagBinding(XElement parentObjectList, string tagName, Func<string> allocId)
        {
            if (string.IsNullOrWhiteSpace(tagName)) return;

            parentObjectList.Add(new XElement("Hmi.Screen.Property",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Properties"),
                new XElement("AttributeList",
                    new XElement("Name", "ProcessValue")),
                new XElement("ObjectList",
                    new XElement("Hmi.Dynamic.TagConnectionDynamic",
                        new XAttribute("ID", allocId()),
                        new XAttribute("CompositionName", "Dynamic"),
                        new XElement("AttributeList",
                            new XElement("Indirect", "false")),
                        new XElement("LinkList",
                            new XElement("Tag",
                                new XAttribute("TargetID", "@OpenLink"),
                                new XElement("Name", tagName.Trim())))))));
        }

        public static void AddAppearanceAnimation(XElement parentObjectList, HmiAppearanceAnimationSpec anim, Func<string> allocId)
        {
            if (anim == null || string.IsNullOrWhiteSpace(anim.Tag) || anim.Ranges == null || anim.Ranges.Count == 0)
                return;

            var animChildren = new XElement("ObjectList",
                new XElement("Hmi.Dynamic.TagElementTrigger",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "RangeTag"),
                    new XElement("LinkList",
                        new XElement("Tag",
                            new XAttribute("TargetID", "@OpenLink"),
                            new XElement("Name", anim.Tag.Trim())))));

            foreach (var r in anim.Ranges)
            {
                animChildren.Add(new XElement("Hmi.Dynamic.Range",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "RangeValues"),
                    new XElement("AttributeList",
                        new XElement("BackColor", string.IsNullOrWhiteSpace(r.BackColor) ? "0, 255, 0" : r.BackColor.Trim()),
                        new XElement("FlashingType", string.IsNullOrWhiteSpace(r.Flashing) ? "No" : r.Flashing.Trim()),
                        new XElement("ForeColor", string.IsNullOrWhiteSpace(r.ForeColor) ? "0, 0, 0" : r.ForeColor.Trim()),
                        new XElement("LowerLimit", r.From.ToString(CultureInfo.InvariantCulture)),
                        new XElement("UpperLimit", r.To.ToString(CultureInfo.InvariantCulture)))));
            }

            parentObjectList.Add(new XElement("Hmi.Dynamic.RangeAppearanceAnimation",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", "Animations"),
                new XElement("AttributeList",
                    new XElement("Name", "RangeAppearanceAnimation")),
                animChildren));
        }
    }
}
