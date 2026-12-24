using System.Collections.Generic;
using System.Xml.Linq;

namespace TiaGen.Core.Lad
{
    /// <summary>FlgNet/v4 graph builder: rung logic first, then the outputs.</summary>
    internal static class FlgNetBuilder
    {
        public static XElement BuildFlgNet(LadNetworkSpec network)
        {
            var graph = new FlgNetGraph();
            Build(graph, network);
            return graph.ToXElement();
        }

        private static void Build(FlgNetGraph graph, LadNetworkSpec net)
        {
            var timersAndCounters = new LadTimerCounterEmitter(graph);
            var logic = new LadLogicEmitter(graph, timersAndCounters);
            var outputs = new LadOutputEmitter(graph, logic, timersAndCounters);

            PinRef rungTail = net.Logic != null
                ? logic.EmitLogic(net.Logic, PinRef.Powerrail)
                : PinRef.Powerrail;

            foreach (var output in net.Outputs ?? new List<LadOutputNode>())
            {
                outputs.EmitOutput(output, rungTail);
            }
        }
    }
}
