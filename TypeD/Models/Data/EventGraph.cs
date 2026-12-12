namespace TypeD.Models.Data
{
    /// <summary>
    /// The event connections of a component, edited as a graph. Each connection subscribes a generated handler of the
    /// component or an exposed input on a target node to an event that reaches a node of the graph.
    /// </summary>
    /// <remarks>Node keys are <see cref="EventGraph.SelfKey"/>, a path of child IDs separated by <c>/</c> from the
    /// component to a descendant, or the global connector key <see cref="GlobalKey"/>.</remarks>
    public class EventGraph
    {
        /// <summary>The key of the component itself.</summary>
        public const string SelfKey = "";
        /// <summary>The key of the connector for global events.</summary>
        public const string GlobalKey = "$global";

        /// <summary>Gets or sets the nodes that have been placed or given event ports.</summary>
        public List<EventGraphNode> Nodes { get; set; } = new();
        /// <summary>Gets or sets the connections between event ports and handlers.</summary>
        public List<EventConnection> Connections { get; set; } = new();
        /// <summary>Gets or sets retained handler signatures, including disconnected handlers, so user implementations keep compiling.</summary>
        public List<EventGraphHandler> Handlers { get; set; } = new();

        /// <summary>Gets whether the graph has no nodes, connections, or retained handlers.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsEmpty => Nodes.Count == 0 && Connections.Count == 0 && Handlers.Count == 0;

        /// <summary>Initializes an empty graph.</summary>
        public EventGraph()
        {
        }

        /// <summary>Initializes a deep copy of <paramref name="source"/>.</summary>
        public EventGraph(EventGraph source)
        {
            Nodes = source?.Nodes.Select(node => new EventGraphNode(node)).ToList() ?? new();
            Connections = source?.Connections.Select(connection => new EventConnection(connection)).ToList() ?? new();
            Handlers = source?.Handlers.Select(handler => new EventGraphHandler
            {
                Name = handler.Name, EventType = handler.EventType, TargetType = handler.TargetType
            }).ToList() ?? new();
        }

        /// <summary>Gets the node with <paramref name="key"/>, or <see langword="null"/>.</summary>
        public EventGraphNode GetNode(string key) => Nodes.FirstOrDefault(node => node.Key == (key ?? SelfKey));

        /// <summary>Returns whether <paramref name="key"/> is a connector key rather than the component or a descendant.</summary>
        public static bool IsConnectorKey(string key) => key == GlobalKey;
    }

    /// <summary>A persistent partial-handler signature owned by the graph's component.</summary>
    public class EventGraphHandler
    {
        /// <summary>Gets or sets the handler's method name.</summary>
        public string Name { get; set; }
        /// <summary>Gets or sets the event type's full name.</summary>
        public string EventType { get; set; }
        /// <summary>Gets or sets the target type's full name, or null when targeting the graph owner.</summary>
        public string TargetType { get; set; }
    }

    /// <summary>A node of an <see cref="EventGraph"/>, with its position and its event ports.</summary>
    public class EventGraphNode
    {
        /// <summary>Gets or sets the key of the node, see <see cref="EventGraph"/>.</summary>
        public string Key { get; set; } = EventGraph.SelfKey;
        /// <summary>Gets or sets the horizontal position, or <see langword="null"/> to place the node automatically.</summary>
        public double? X { get; set; }
        /// <summary>Gets or sets the vertical position, or <see langword="null"/> to place the node automatically.</summary>
        public double? Y { get; set; }
        /// <summary>Gets or sets the node width, or null to use the editor's default width.</summary>
        public double? Width { get; set; }
        /// <summary>Gets or sets the node height, or null to fit its visible event ports.</summary>
        public double? Height { get; set; }
        /// <summary>Gets or sets whether only event ports with outgoing connections are displayed.</summary>
        public bool ConnectedEventsOnly { get; set; }
        /// <summary>Gets or sets the full names of the event types shown as ports.</summary>
        public List<string> Events { get; set; } = new();

        /// <summary>Initializes a node.</summary>
        public EventGraphNode()
        {
        }

        /// <summary>Initializes a copy of <paramref name="source"/>.</summary>
        public EventGraphNode(EventGraphNode source)
        {
            Key = source.Key;
            X = source.X;
            Y = source.Y;
            Width = source.Width;
            Height = source.Height;
            ConnectedEventsOnly = source.ConnectedEventsOnly;
            Events = source.Events.ToList();
        }
    }

    /// <summary>
    /// Subscribes an input or generated handler to the events of type <see cref="EventType"/> that reach <see cref="Source"/>.
    /// A named <see cref="Input"/> invokes the target's exposed method. Otherwise the handler is a partial method of
    /// the component, given the <see cref="Target"/> object unless it is the component itself.
    /// </summary>
    public class EventConnection
    {
        /// <summary>Gets or sets the key of the node whose events are handled.</summary>
        public string Source { get; set; } = EventGraph.SelfKey;
        /// <summary>Gets or sets the full name of the event type.</summary>
        public string EventType { get; set; }
        /// <summary>Gets or sets the key of the node the handler reacts with, the component or a descendant.</summary>
        public string Target { get; set; } = EventGraph.SelfKey;
        /// <summary>Gets or sets the exposed signal property's name; null identifies a legacy type-only connection.</summary>
        public string Signal { get; set; }
        /// <summary>Gets or sets the named input on the target; null retains the generated partial-handler connection.</summary>
        public string Input { get; set; }
        /// <summary>Gets or sets the name of the generated partial handler method.</summary>
        public string Handler { get; set; }

        /// <summary>Initializes a connection.</summary>
        public EventConnection()
        {
        }

        /// <summary>Initializes a copy of <paramref name="source"/>.</summary>
        public EventConnection(EventConnection source)
        {
            Source = source.Source;
            EventType = source.EventType;
            Signal = source.Signal;
            Input = source.Input;
            Target = source.Target;
            Handler = source.Handler;
        }
    }
}
