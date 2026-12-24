using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiScriptSummary
    {
        public string Folder { get; set; }
        public string Name { get; set; }
        public string FunctionType { get; set; }
        public List<string> Parameters { get; set; }
        public string Code { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }
}
