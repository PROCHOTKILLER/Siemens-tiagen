using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace TiaGen.Core.IO
{
    /// <summary>Loads XML without DTDs or external entities.</summary>
    public static class SafeXml
    {
        public static XDocument LoadFile(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (XmlReader reader = XmlReader.Create(stream, CreateSettings()))
                return XDocument.Load(reader);
        }

        private static XmlReaderSettings CreateSettings() => new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };
    }
}
