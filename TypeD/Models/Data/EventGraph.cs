namespace TypeD.Models.Data
{
    /// <summary>
    /// The event connections of a component, edited as a graph. Connections can route component events through
    /// graph-owned repeaters before reaching an exposed input or generated handler.
    /// </summary>
    /// <remarks>Component node keys are <see cref="EventGraph.SelfKey"/> or a path of child IDs separated by <c>/</c>.
    /// Repeater nodes use graph-owned keys, and global event connections use <see cref="GlobalKey"/>.</remarks>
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
        /// <summary>Gets or sets the named handler inputs declared by this reusable component.</summary>
        public List<EventGraphPort> Inputs { get; set; } = new();
        /// <summary>Gets or sets the named event signals declared by this reusable component.</summary>
        public List<EventGraphPort> Emitters { get; set; } = new();
        /// <summary>Gets or sets the groups used to organize graph nodes.</summary>
        public List<EventGraphGroup> Groups { get; set; } = new();

        /// <summary>Gets whether the graph has no nodes, connections, retained handlers, or groups.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsEmpty => Nodes.Count == 0 && Connections.Count == 0 && Handlers.Count == 0 &&
            Inputs.Count == 0 && Emitters.Count == 0 && Groups.Count == 0;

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
            Inputs = source?.Inputs.Select(port => new EventGraphPort { Name = port.Name, EventType = port.EventType }).ToList() ?? new();
            Emitters = source?.Emitters.Select(port => new EventGraphPort { Name = port.Name, EventType = port.EventType, TimelineOwned = port.TimelineOwned }).ToList() ?? new();
            Groups = source?.Groups.Select(group => new EventGraphGroup(group)).ToList() ?? new();
        }

        /// <summary>Gets the node with <paramref name="key"/>, or <see langword="null"/>.</summary>
        public EventGraphNode GetNode(string key) => Nodes.FirstOrDefault(node => node.Key == (key ?? SelfKey));

        /// <summary>Returns whether <paramref name="key"/> is a connector key rather than the component or a descendant.</summary>
        public static bool IsConnectorKey(string key) => key == GlobalKey;
    }

    /// <summary>A named, typed input or emitter declared on a reusable component.</summary>
    public class EventGraphPort
    {
        /// <summary>Gets or sets the public C# member name.</summary>
        public string Name { get; set; }
        /// <summary>Gets or sets the event payload type's full name.</summary>
        public string EventType { get; set; }
        /// <summary>Gets or sets whether this emitter is managed by animation timeline markers.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool TimelineOwned { get; set; }
    }

    /// <summary>A named, colored group of graph nodes and child groups with its canvas bounds.</summary>
    public class EventGraphGroup
    {
        /// <summary>Gets or sets the group's unique identifier.</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>Gets or sets the identifier of the parent group, or null when this is a top-level group.</summary>
        public string ParentGroupId { get; set; }
        /// <summary>Gets or sets the child instance whose initial graph layout was imported into this group.</summary>
        public string ImportedComponentKey { get; set; }
        /// <summary>Gets or sets the group's display name.</summary>
        public string Name { get; set; } = "Group";
        /// <summary>Gets or sets the background color in Avalonia color notation.</summary>
        public string Color { get; set; } = "#603A6480";
        /// <summary>Gets or sets the horizontal position.</summary>
        public double X { get; set; }
        /// <summary>Gets or sets the vertical position.</summary>
        public double Y { get; set; }
        /// <summary>Gets or sets the width.</summary>
        public double Width { get; set; } = 400;
        /// <summary>Gets or sets the height.</summary>
        public double Height { get; set; } = 300;
        /// <summary>Gets or sets whether the group's nodes are hidden in the graph.</summary>
        public bool Collapsed { get; set; }
        /// <summary>Gets or sets whether directly contained nodes and groups are locked against individual movement and resizing.</summary>
        public bool ContentLocked { get; set; }
        /// <summary>Gets or sets the keys of nodes attached to the group.</summary>
        public List<string> Nodes { get; set; } = new();

        /// <summary>Initializes a group.</summary>
        public EventGraphGroup() { }

        /// <summary>Initializes a deep copy of a group.</summary>
        public EventGraphGroup(EventGraphGroup source)
        {
            Id = source.Id;
            ParentGroupId = source.ParentGroupId;
            ImportedComponentKey = source.ImportedComponentKey;
            Name = source.Name;
            Color = source.Color;
            X = source.X;
            Y = source.Y;
            Width = source.Width;
            Height = source.Height;
            Collapsed = source.Collapsed;
            ContentLocked = source.ContentLocked;
            Nodes = source.Nodes.ToList();
        }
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

    /// <summary>A positioned component or repeater node of an <see cref="EventGraph"/>.</summary>
    public class EventGraphNode
    {
        /// <summary>Gets or sets the key of the node, see <see cref="EventGraph"/>.</summary>
        public string Key { get; set; } = EventGraph.SelfKey;
        /// <summary>Gets or sets the repeater kind when this is a graph-owned repeater rather than a component node.</summary>
        public EventRepeaterKind? Repeater { get; set; }
        /// <summary>Gets or sets the implementation name of a graph-owned condition repeater, or null for other nodes.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string CustomConditionName { get; set; }
        /// <summary>Gets or sets the output selection: null for the triggering event, "TypeOEvent" for a new event, or an input name.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string RepeaterOutput { get; set; }
        /// <summary>Gets or sets the horizontal position, or <see langword="null"/> to place the node automatically.</summary>
        public double? X { get; set; }
        /// <summary>Gets or sets the vertical position, or <see langword="null"/> to place the node automatically.</summary>
        public double? Y { get; set; }
        /// <summary>Gets or sets the node width, or null to use the editor's default width.</summary>
        public double? Width { get; set; }
        /// <summary>Gets or sets the node height, or null to fit its visible event ports.</summary>
        public double? Height { get; set; }
        /// <summary>Gets or sets the hidden marker's horizontal offset from 14 units beyond its visible ancestor's right edge.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public double? HiddenMarkerX { get; set; }
        /// <summary>Gets or sets the hidden marker's vertical offset from 38 units below its visible ancestor's top edge.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public double? HiddenMarkerY { get; set; }
        /// <summary>Gets or sets whether only event ports with outgoing connections are displayed.</summary>
        public bool ConnectedEventsOnly { get; set; }
        /// <summary>Gets or sets optional alias filters keyed by signal name and payload type.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string> SignalAliases { get; set; }
        /// <summary>Gets or sets the additional alias-specific ports for each signal.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, List<string>> SignalAliasPorts { get; set; }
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
            Repeater = source.Repeater;
            CustomConditionName = source.CustomConditionName;
            RepeaterOutput = source.RepeaterOutput;
            X = source.X;
            Y = source.Y;
            Width = source.Width;
            Height = source.Height;
            HiddenMarkerX = source.HiddenMarkerX;
            HiddenMarkerY = source.HiddenMarkerY;
            ConnectedEventsOnly = source.ConnectedEventsOnly;
            SignalAliases = source.SignalAliases == null ? null : new Dictionary<string, string>(source.SignalAliases, StringComparer.Ordinal);
            SignalAliasPorts = source.SignalAliasPorts?.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal);
            Events = source.Events.ToList();
        }
    }

    /// <summary>The event-gate behavior of a graph-owned repeater node.</summary>
    public enum EventRepeaterKind
    {
        /// <summary>Immediately emits an output for each event received on its input.</summary>
        PassThrough,
        /// <summary>Emits once per frame when both inputs receive an event in that frame.</summary>
        And,
        /// <summary>Emits once per frame when either input first receives an event.</summary>
        Or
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
        /// <summary>Gets or sets the source alias; an empty string explicitly selects the unfiltered signal.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string SourceAlias { get; set; }
        /// <summary>Gets or sets the named input on the target; null retains the generated partial-handler connection.</summary>
        public string Input { get; set; }
        /// <summary>Gets or sets the name of the generated partial handler method.</summary>
        public string Handler { get; set; }
        /// <summary>Gets or sets the configured input payload properties, serialized using their property definitions.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, System.Text.Json.JsonElement> PayloadValues { get; set; }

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
            SourceAlias = source.SourceAlias;
            Input = source.Input;
            Target = source.Target;
            Handler = source.Handler;
            PayloadValues = source.PayloadValues?.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        }
    }
}
