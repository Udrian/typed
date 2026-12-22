using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using TypeD;
using TypeD.Code;
using TypeD.Components;
using TypeD.Helpers;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.DTO;
using TypeD.Models.Data.SaveContexts;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers.Interfaces;

namespace TypeDTest;

public class FormatVersionTests
{
    [Fact]
    public async Task EventGraphPersistsAndInstancesHaveIndependentCopies()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        var path = provider.GetPath(project, "Game.Player");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        JSON.Serialize(new ComponentDTO
        {
            ClassName = "Player", Namespace = "Game",
            TemplateClass = typeof(LoadableTestTemplate).FullName,
            BaseInheritedComponent = "", Interfaces = new(),
            EventGraph = new EventGraph
            {
                Inputs = new() { new EventGraphPort { Name = "ReceivePing", EventType = "Game.Ping" } },
                Emitters = new() { new EventGraphPort { Name = "SendPing", EventType = "Game.Ping" } },
                Nodes = new() { new EventGraphNode { Key = "", X = 42, Y = 90, Width = 320, Height = 240, HiddenMarkerX = -25, HiddenMarkerY = 60, ConnectedEventsOnly = true, Events = new() { "Game.Ping" } },
                    new EventGraphNode { Key = "$repeater", Repeater = EventRepeaterKind.And, RepeaterOutput = "B" } },
                Connections = new()
                {
                    new EventConnection { Source = "$global", Signal = "Ping", EventType = "Game.Ping", Handler = "OnPing" },
                    new EventConnection { Source = "", Signal = "Ping", EventType = "Game.Ping", Target = "child", Input = "Hide" }
                },
                Groups = new()
                {
                    new EventGraphGroup { Id = "group1", ImportedComponentKey = "child", Name = "Events", Color = "#80446688", Collapsed = true, ContentLocked = true,
                        X = -20, Y = 40, Width = 500, Height = 350, Nodes = new() { "", "child" } }
                },
            }
        }, path);
        var loaded = provider.Load(project, "Game.Player");
        var clone = provider.CreateInstance(project, loaded);
        clone.EventGraph.Nodes[0].Events.Clear();
        clone.EventGraph.Nodes[0].ConnectedEventsOnly = false;
        clone.EventGraph.Nodes[0].Width = 400;
        clone.EventGraph.Nodes[0].Height = 300;
        clone.EventGraph.Nodes[0].HiddenMarkerX = 0;
        clone.EventGraph.Nodes[0].HiddenMarkerY = 0;
        clone.EventGraph.Nodes[1].RepeaterOutput = "A";
        clone.EventGraph.Connections[0].Handler = "OtherHandler";
        clone.EventGraph.Connections[0].Signal = "OtherPing";
        clone.EventGraph.Connections[1].Input = "Show";
        clone.EventGraph.Inputs[0].Name = "OtherInput";
        clone.EventGraph.Emitters[0].EventType = "Game.Other";
        Assert.Equal("ReceivePing", Assert.Single(loaded.EventGraph.Inputs).Name);
        Assert.Equal("Game.Ping", Assert.Single(loaded.EventGraph.Emitters).EventType);
        clone.EventGraph.Groups[0].Name = "Changed";
        clone.EventGraph.Groups[0].Collapsed = false;
        clone.EventGraph.Groups[0].ContentLocked = false;
        clone.EventGraph.Groups[0].Nodes.Clear();
        Assert.Equal("Game.Ping", Assert.Single(loaded.EventGraph.Nodes[0].Events));
        Assert.Equal("OnPing", loaded.EventGraph.Connections[0].Handler);
        Assert.Equal("Ping", loaded.EventGraph.Connections[0].Signal);
        Assert.Equal("Hide", loaded.EventGraph.Connections[1].Input);
        Assert.True(loaded.EventGraph.Nodes[0].ConnectedEventsOnly);
        Assert.Equal(320, loaded.EventGraph.Nodes[0].Width);
        Assert.Equal(240, loaded.EventGraph.Nodes[0].Height);
        Assert.Equal(-25, loaded.EventGraph.Nodes[0].HiddenMarkerX);
        Assert.Equal("B", loaded.EventGraph.Nodes[1].RepeaterOutput);
        Assert.Equal(60, loaded.EventGraph.Nodes[0].HiddenMarkerY);
        Assert.Equal("Events", loaded.EventGraph.Groups[0].Name);
        Assert.Equal("child", clone.EventGraph.Groups[0].ImportedComponentKey);
        Assert.True(loaded.EventGraph.Groups[0].Collapsed);
        Assert.True(loaded.EventGraph.Groups[0].ContentLocked);
        Assert.Equal(new[] { "", "child" }, loaded.EventGraph.Groups[0].Nodes);
        loaded.EventGraph.Nodes[0].X = 120;
        var save = new ComponentSaveContext();
        save.Init(resources, project);
        save.Components.Add(loaded);
        await save.SaveAction(project);
        var reloaded = provider.Load(project, "Game.Player");
        Assert.Equal("ReceivePing", Assert.Single(reloaded.EventGraph.Inputs).Name);
        Assert.Equal("SendPing", Assert.Single(reloaded.EventGraph.Emitters).Name);
        Assert.Equal("Game.Ping", reloaded.EventGraph.Emitters[0].EventType);
        Assert.Equal(120, reloaded.EventGraph.Nodes[0].X);
        Assert.True(reloaded.EventGraph.Nodes[0].ConnectedEventsOnly);
        Assert.Equal(320, reloaded.EventGraph.Nodes[0].Width);
        Assert.Equal(240, reloaded.EventGraph.Nodes[0].Height);
        Assert.Equal(-25, reloaded.EventGraph.Nodes[0].HiddenMarkerX);
        Assert.Equal("B", reloaded.EventGraph.Nodes[1].RepeaterOutput);
        Assert.Equal(60, reloaded.EventGraph.Nodes[0].HiddenMarkerY);
        Assert.Equal("Game.Ping", Assert.Single(reloaded.EventGraph.Nodes[0].Events));
        Assert.Equal("OnPing", reloaded.EventGraph.Connections[0].Handler);
        Assert.Equal("Ping", reloaded.EventGraph.Connections[0].Signal);
        Assert.Equal("Hide", reloaded.EventGraph.Connections[1].Input);
        Assert.Null(reloaded.EventGraph.Connections[1].Handler);
        var group = Assert.Single(reloaded.EventGraph.Groups);
        Assert.Equal("group1", group.Id);
        Assert.Equal("child", group.ImportedComponentKey);
        Assert.Equal("Events", group.Name);
        Assert.Equal("#80446688", group.Color);
        Assert.True(group.Collapsed);
        Assert.True(group.ContentLocked);
        Assert.Equal((-20d, 40d, 500d, 350d), (group.X, group.Y, group.Width, group.Height));
        Assert.Equal(new[] { "", "child" }, group.Nodes);
    }

    [Fact]
    public void EventGraphWithOnlyGroupsIsNotEmpty()
    {
        var graph = new EventGraph();
        graph.Groups.Add(new EventGraphGroup());
        Assert.False(graph.IsEmpty);
        var oldGroup = JsonSerializer.Deserialize<EventGraphGroup>("""{"Name":"Old group"}""");
        Assert.Null(oldGroup.ImportedComponentKey);
        Assert.False(oldGroup.Collapsed);
        Assert.False(oldGroup.ContentLocked);
    }

    private static IFormatVersionModel CreateModel()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        return resources.Get<IFormatVersionModel>();
    }

    [Theory]
    [InlineData(FormatDocumentKind.Project)]
    [InlineData(FormatDocumentKind.Component)]
    public void UnversionedDocumentsUpgradeFromZeroWithoutChangingTheirInput(FormatDocumentKind kind)
    {
        var versions = CreateModel();
        var original = JsonNode.Parse("""{"Name":"Before","Nested":{"Value":42}}""").AsObject();
        var upgraded = versions.Upgrade(original, kind);

        Assert.False(original.ContainsKey("FormatVersions"));
        Assert.Equal(1, upgraded["FormatVersions"]["TypeD"].GetValue<int>());
        Assert.Equal(42, upgraded["Nested"]["Value"].GetValue<int>());
        Assert.True(JsonNode.DeepEquals(upgraded, versions.Upgrade(upgraded, kind)));
    }

    [Fact]
    public void ModuleConversionsRunConsecutivelyOnRawJsonBeforeDeserialization()
    {
        var versions = CreateModel();
        var calls = new List<int>();
        using var registration = versions.Register("ExampleModule", new FormatVersionDefinition(
            FormatDocumentKind.Component, 2, new Dictionary<int, Action<JsonObject>>
            {
                [0] = json =>
                {
                    calls.Add(0);
                    json["ClassName"] = json["OldName"]?.DeepClone();
                    json.Remove("OldName");
                },
                [1] = json =>
                {
                    calls.Add(1);
                    json["CustomProperties"] = new JsonArray();
                }
            }));

        var upgraded = versions.Upgrade(JsonNode.Parse("""{"OldName":"Player"}""").AsObject(), FormatDocumentKind.Component);
        var dto = upgraded.Deserialize<ComponentDTO>();

        Assert.Equal(new[] { 0, 1 }, calls);
        Assert.Equal("Player", dto.ClassName);
        Assert.Empty(dto.CustomProperties);
        Assert.Equal(2, dto.FormatVersions["ExampleModule"]);
        versions.Upgrade(upgraded, FormatDocumentKind.Component);
        Assert.Equal(2, calls.Count);
    }

    [Fact]
    public void FormatsAreIndependentAndOnlyNeededStepsRun()
    {
        var versions = CreateModel();
        using var component = versions.Register("Example", new FormatVersionDefinition(FormatDocumentKind.Component, 3,
            new Dictionary<int, Action<JsonObject>> { [2] = json => json["Converted"] = true }));
        using var project = versions.Register("Example", new FormatVersionDefinition(FormatDocumentKind.Project, 1,
            new Dictionary<int, Action<JsonObject>> { [0] = json => json["ProjectConverted"] = true }));
        var upgraded = versions.Upgrade(
            JsonNode.Parse("""{"FormatVersions":{"TypeD":1,"Example":2}}""").AsObject(), FormatDocumentKind.Component);

        Assert.True(upgraded["Converted"].GetValue<bool>());
        Assert.False(upgraded.ContainsKey("ProjectConverted"));
        Assert.Equal(3, upgraded["FormatVersions"]["Example"].GetValue<int>());
        var projectJson = versions.Upgrade(new JsonObject(), FormatDocumentKind.Project);
        Assert.True(projectJson["ProjectConverted"].GetValue<bool>());
        Assert.Equal(1, projectJson["FormatVersions"]["Example"].GetValue<int>());
    }

    [Theory]
    [InlineData("""{"FormatVersions":null}""")]
    [InlineData("""{"FormatVersions":1}""")]
    [InlineData("""{"FormatVersions":{"TypeD":-1}}""")]
    [InlineData("""{"FormatVersions":{"TypeD":"1"}}""")]
    [InlineData("""{"FormatVersions":{"TypeD":1.5}}""")]
    [InlineData("""{"FormatVersions":{"TypeD":2}}""")]
    [InlineData("""{"FormatVersions":{"MissingModule":1}}""")]
    public void InvalidOrUnsupportedVersionsAreRejected(string json)
    {
        Assert.Throws<InvalidDataException>(() =>
            CreateModel().Upgrade(JsonNode.Parse(json).AsObject(), FormatDocumentKind.Component));
    }

    [Fact]
    public void CoreOnlyBootstrapDefersModuleVersionsWithoutWriting()
    {
        var versions = CreateModel();
        using var directory = new TestDirectory();
        var path = directory.File("Game.typeo");
        var json = """{"ProjectName":"Game","FormatVersions":{"TypeD":1,"Example":5}}""";
        File.WriteAllText(path, json);

        var bootstrap = versions.Read<JsonObject>(path, FormatDocumentKind.Project, coreOnly: true);

        Assert.Equal("Game", bootstrap["ProjectName"].GetValue<string>());
        Assert.Equal(json, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(directory.Path));
        Assert.Throws<InvalidDataException>(() => versions.Read<JsonObject>(path, FormatDocumentKind.Project));
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void MissingStepsAndConverterFailuresDoNotMutateTheInput()
    {
        var versions = CreateModel();
        var input = new JsonObject { ["Original"] = true };
        using (versions.Register("MissingStep", new FormatVersionDefinition(FormatDocumentKind.Project, 2,
            new Dictionary<int, Action<JsonObject>> { [0] = json => json["Changed"] = true })))
        {
            var failure = Assert.Throws<InvalidDataException>(() => versions.Upgrade(input, FormatDocumentKind.Project));
            Assert.Contains("from version 1 to 2", failure.Message);
        }
        using (versions.Register("Throwing", new FormatVersionDefinition(FormatDocumentKind.Project, 1,
            new Dictionary<int, Action<JsonObject>>
            {
                [0] = json =>
                {
                    json["Changed"] = true;
                    throw new InvalidOperationException("Bad source data");
                }
            })))
        {
            var failure = Assert.Throws<InvalidDataException>(() => versions.Upgrade(input, FormatDocumentKind.Project));
            Assert.Contains("Throwing", failure.Message);
            Assert.IsType<InvalidOperationException>(failure.InnerException);
        }
        Assert.Single(input);
        Assert.True(input["Original"].GetValue<bool>());
    }

    [Fact]
    public void SuccessfulUpgradeBacksUpOriginalAndDoesNotRepeatOnNextRead()
    {
        var versions = CreateModel();
        using var directory = new TestDirectory();
        var path = directory.File("Player.component");
        var original = """{ "ClassName": "Player", "ModuleData": { "Value": 42 } }""";
        File.WriteAllText(path, original);

        var dto = versions.Read<ComponentDTO>(path, FormatDocumentKind.Component);

        Assert.Equal(1, dto.FormatVersions["TypeD"]);
        Assert.Equal(42, dto.ExtensionData["ModuleData"].GetProperty("Value").GetInt32());
        var backup = Assert.Single(Directory.GetFiles(directory.Path, "*.bak"));
        Assert.Equal(original, File.ReadAllText(backup));
        var persisted = File.ReadAllText(path);
        versions.Read<ComponentDTO>(path, FormatDocumentKind.Component);
        Assert.Equal(persisted, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(directory.Path, "*.bak"));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public void BatchUpgradePreflightsEveryFileBeforeWritingAny()
    {
        var versions = CreateModel();
        using var directory = new TestDirectory();
        var project = directory.File("Game.typeo");
        var component = directory.File("Player.component");
        File.WriteAllText(project, """{"ProjectName":"Game"}""");
        var future = """{"ClassName":"Player","FormatVersions":{"TypeD":999}}""";
        File.WriteAllText(component, future);
        var files = new[] { (project, FormatDocumentKind.Project), (component, FormatDocumentKind.Component) };

        Assert.Throws<InvalidDataException>(() => versions.UpgradeFiles(files));

        Assert.Equal("""{"ProjectName":"Game"}""", File.ReadAllText(project));
        Assert.Equal(future, File.ReadAllText(component));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.bak"));
        File.WriteAllText(component, """{"ClassName":"Player"}""");
        Assert.True(versions.UpgradeFiles(files));
        Assert.Equal(2, Directory.GetFiles(directory.Path, "*.bak").Length);
        Assert.False(versions.UpgradeFiles(files));
    }

    [Fact]
    public void ConversionAndDeserializationFailuresLeaveOriginalFilesUntouched()
    {
        var versions = CreateModel();
        using var directory = new TestDirectory();
        var path = directory.File("Broken.component");
        var original = """{"ClassName":42}""";
        File.WriteAllText(path, original);

        var error = Assert.Throws<InvalidDataException>(() => versions.Read<ComponentDTO>(path, FormatDocumentKind.Component));

        Assert.Contains(path, error.Message);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.bak"));
    }

    [Fact]
    public void UnsupportedFutureModuleAndThrowingConversionsDoNotWriteFiles()
    {
        var versions = CreateModel();
        using var module = versions.Register("Example", new FormatVersionDefinition(FormatDocumentKind.Component, 1,
            new Dictionary<int, Action<JsonObject>> { [0] = _ => throw new InvalidOperationException("Invalid old data") }));
        using var directory = new TestDirectory();
        var path = directory.File("Player.component");
        var future = """{"ClassName":"Player","FormatVersions":{"TypeD":1,"Example":2}}""";
        File.WriteAllText(path, future);

        var error = Assert.Throws<InvalidDataException>(() => versions.Read<ComponentDTO>(path, FormatDocumentKind.Component));
        Assert.Contains("Unsupported future", error.Message);
        Assert.Equal(future, File.ReadAllText(path));

        var legacy = """{"ClassName":"Player"}""";
        File.WriteAllText(path, legacy);
        error = Assert.Throws<InvalidDataException>(() => versions.Read<ComponentDTO>(path, FormatDocumentKind.Component));
        Assert.Contains("from version 0 to 1", error.Message);
        Assert.Equal(legacy, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(directory.Path));
    }

    [Fact]
    public void RegistrationIsUniqueScopedAndCanBeReplacedAfterUnload()
    {
        var versions = CreateModel();
        var definition = new FormatVersionDefinition(FormatDocumentKind.Component, 1,
            new Dictionary<int, Action<JsonObject>> { [0] = _ => { } });
        var registration = versions.Register("Example", definition);
        Assert.Throws<InvalidOperationException>(() => versions.Register("Example", definition));
        Assert.Equal(1, versions.GetCurrentVersions(FormatDocumentKind.Component)["Example"]);
        registration.Dispose();
        registration.Dispose();
        Assert.False(versions.GetCurrentVersions(FormatDocumentKind.Component).ContainsKey("Example"));
        using var replacement = versions.Register("Example", definition);
        Assert.Equal(1, versions.GetCurrentVersions(FormatDocumentKind.Component)["Example"]);
    }

    [Fact]
    public void ModuleLifecycleRegistersBeforeInitializationAndCleansUpAfterUnloadAndFailure()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var versions = resources.Get<IFormatVersionModel>();
        var model = resources.Get<IModuleModel>();
        model.Init(resources);
        var typeO = (ModuleTypeO)Activator.CreateInstance(typeof(ModuleTypeO), nonPublic: true);
        typeO.DevModuleName = "FormatVersionTests";
        var module = new TypeD.Models.Data.Module { Name = "LifecycleTest", Version = "0.1.0" };
        typeof(TypeD.Models.Data.Module).GetProperty(nameof(module.TypeO)).SetValue(module, typeO);
        typeof(TypeD.Models.Data.Module).GetProperty("DevAssembly", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(module, typeof(ConversionInitializer).Assembly);
        var initialize = model.GetType().GetMethod("InitializeTypeD", BindingFlags.Instance | BindingFlags.NonPublic);
        var uninitialize = model.GetType().GetMethod("UninitializeTypeD", BindingFlags.Instance | BindingFlags.NonPublic);

        initialize.Invoke(model, new object[] { null, module });
        Assert.Equal(1, versions.GetCurrentVersions(FormatDocumentKind.Component)["LifecycleTest"]);
        uninitialize.Invoke(model, new object[] { module });
        Assert.False(versions.GetCurrentVersions(FormatDocumentKind.Component).ContainsKey("LifecycleTest"));
        initialize.Invoke(model, new object[] { null, module });
        uninitialize.Invoke(model, new object[] { module });

        using var directory = new TestDirectory();
        var error = Assert.Throws<TargetInvocationException>(() =>
            initialize.Invoke(model, new object[] { CreateProject(directory.Path), module }));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.False(versions.GetCurrentVersions(FormatDocumentKind.Component).ContainsKey("LifecycleTest"));
    }

    [Fact]
    public void SavingCannotSkipRequiredModuleConversions()
    {
        var versions = CreateModel();
        using var module = versions.Register("Example", new FormatVersionDefinition(
            FormatDocumentKind.Component, 2, new Dictionary<int, Action<JsonObject>>()));

        Assert.Throws<InvalidDataException>(() => versions.GetCurrentVersions(FormatDocumentKind.Component,
            new Dictionary<string, int> { ["TypeD"] = 1, ["Example"] = 1 }));
        Assert.Throws<InvalidDataException>(() => versions.GetCurrentVersions(FormatDocumentKind.Component,
            new Dictionary<string, int> { ["TypeD"] = 1 }));
        Assert.Equal(2, versions.GetCurrentVersions(FormatDocumentKind.Component)["Example"]);
    }

    [Fact]
    public async Task ProjectSaveStampsVersionsAndPreservesModuleFields()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var dataType = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var data = JsonSerializer.Deserialize("""{"ProjectName":"Game","ModuleData":{"Value":42}}""",
            dataType.GetParameters()[1].ParameterType);
        var project = (Project)dataType.Invoke(new[] { directory.Path, data });

        await provider.Save(project);

        var saved = JsonNode.Parse(File.ReadAllText(project.ProjectFilePath));
        Assert.Equal(1, saved["FormatVersions"]["TypeD"].GetValue<int>());
        Assert.Equal(42, saved["ModuleData"]["Value"].GetValue<int>());
    }

    [Fact]
    public async Task ComponentSaveStampsVersionsAndPreservesModuleFields()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var component = new Component
        {
            ClassName = "Player",
            Namespace = "Game",
            Template = new TestTemplate()
        };
        component.Properties.Add(new Property { Name = "Speed", Type = typeof(int), Value = 5 });
        component.OveriddenProperties.Add(new Property { Name = "Speed", Type = typeof(int), Value = 5 });
        var persisted = (HashSet<string>)typeof(Component).GetProperty("PersistedPropertyOverrides",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
        persisted.Add("Speed");
        component.RemovedCustomProperties.Add("Health");
        var extensions = new Dictionary<string, JsonElement>
        {
            ["ModuleData"] = JsonSerializer.SerializeToElement(new { Value = 42 })
        };
        typeof(Component).GetProperty("ExtensionData", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(component, extensions);
        var save = new ComponentSaveContext();
        save.Init(resources, project);
        save.Components.Add(component);

        await save.SaveAction(project);

        var saved = JsonNode.Parse(File.ReadAllText(provider.GetPath(project, component)));
        Assert.Equal(1, saved["FormatVersions"]["TypeD"].GetValue<int>());
        Assert.Equal(42, saved["ModuleData"]["Value"].GetValue<int>());
        Assert.Equal("Player", saved["ClassName"].GetValue<string>());
        Assert.Equal("Health", saved["RemovedCustomProperties"][0].GetValue<string>());
        Assert.Equal("Speed", saved["Properties"][0]["Name"].GetValue<string>());
        Assert.Equal(5, saved["Properties"][0]["Value"].GetValue<int>());
    }

    [Fact]
    public async Task LoadedComponentSave_PreservesExistingOverridesAndPendingDeletion()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        resources.Get<IHookModel>().AddHook<ExtractPropertiesHook>(hook =>
            hook.Properties.Add(new Property { Name = "Speed", Type = typeof(int), Value = 1 }));
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var path = provider.GetPath(project, "Game.Player");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonSerializer.Serialize(new ComponentDTO
        {
            ClassName = "Player",
            Namespace = "Game",
            TemplateClass = typeof(LoadableTestTemplate).FullName,
            BaseInheritedComponent = "",
            Interfaces = new List<string>(),
            Properties = new List<PropertyDTO> { new() { Name = "Speed", Value = 5 } },
            RemovedCustomProperties = new List<string> { "Health" }
        }));

        var component = provider.Load(project, "Game.Player");
        Assert.Equal(5, component.Properties.Single().Value);
        Assert.True(component.IsRemovedCustomProperty("Game.Player", "Health"));
        var context = resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>(project);
        context.Components.Add(component);
        Assert.Same(component, provider.Load(project, "Game.Player"));

        await context.SaveAction(project);

        var saved = JsonNode.Parse(File.ReadAllText(path));
        Assert.Equal(5, saved["Properties"][0]["Value"].GetValue<int>());
        Assert.Equal("Health", saved["RemovedCustomProperties"][0].GetValue<string>());
    }

    [Fact]
    public async Task EditorPropertyLock_PersistsInChildrenAndSurvivesCloning()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        const string linkName = "$Editor.Link";
        resources.Get<IHookModel>().AddHook<ExtractPropertiesHook>(hook =>
        {
            if (hook.Component.RootBaseComponent.FullName != "Engine.Data") return;
            hook.Component.EditorPropertyReadOnly = (component, property) =>
                property.Name == "Health" && component.Properties.Any(item => item.Name == linkName && item.Value != null);
            hook.Properties.Add(new Property { Name = "ID", Type = typeof(string) });
            hook.Properties.Add(new Property { Name = "Health", Type = typeof(int), Value = 0 });
            hook.Properties.Add(new Property { Name = linkName, Type = typeof(string), Hidden = true, GenerateCode = false });
        });
        provider.AddBaseTypeComponent(new Component { Namespace = "Engine", ClassName = "Data", Template = new LoadableTestTemplate() });
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var templateClass = typeof(LoadableTestTemplate).FullName;
        JSON.Serialize(new ComponentDTO
        {
            ClassName = "Stats", Namespace = "Game", BaseInheritedComponent = "Engine.Data",
            TemplateClass = templateClass, Interfaces = new List<string>()
        }, provider.GetPath(project, "Game.Stats"));
        JSON.Serialize(new ComponentDTO
        {
            ClassName = "Actor", Namespace = "Game", BaseInheritedComponent = "",
            TemplateClass = templateClass, Interfaces = new List<string>(),
            Children = new List<ComponentChildDTO>
            {
                new()
                {
                    ID = "stats-id", FullName = "Game.Stats",
                    Properties = new List<PropertyDTO>
                    {
                        new() { Name = "Health", Value = 42 },
                        new() { Name = linkName, Value = "template-id" }
                    }
                }
            }
        }, provider.GetPath(project, "Game.Actor"));

        var actor = provider.Load(project, "Game.Actor");
        var data = Assert.Single(actor.Children);
        Assert.True(data.IsPropertyReadOnly(data.Properties.Single(property => property.Name == "Health")));
        var save = resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>(project);
        save.Components.Add(actor);
        await save.SaveAction(project);
        save.Components.Clear();

        var reloaded = Assert.Single(provider.Load(project, "Game.Actor").Children);
        var cloned = provider.CreateInstance(project, reloaded);
        Assert.Equal("template-id", cloned.Properties.Single(property => property.Name == linkName).Value);
        Assert.Equal(42, cloned.Properties.Single(property => property.Name == "Health").Value);
        Assert.True(cloned.IsPropertyReadOnly(cloned.Properties.Single(property => property.Name == "Health")));
    }

    [Fact]
    public async Task RenamedPersistedOverride_IsSavedUnderTheNewName()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        resources.Get<IHookModel>().AddHook<ExtractPropertiesHook>(hook =>
            hook.Properties.Add(new Property { Name = "Speed", Type = typeof(int), Value = 1 }));
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var path = provider.GetPath(project, "Game.Player");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonSerializer.Serialize(new ComponentDTO
        {
            ClassName = "Player",
            Namespace = "Game",
            TemplateClass = typeof(LoadableTestTemplate).FullName,
            BaseInheritedComponent = "",
            Interfaces = new List<string>(),
            Properties = new List<PropertyDTO> { new() { Name = "Speed", Value = 5 } }
        }));
        var component = provider.Load(project, "Game.Player");
        component.RenamePersistedPropertyOverride("Speed", "Velocity");
        component.Properties.Single().Name = "Velocity";
        component.OveriddenProperties.Single().Name = "Velocity";
        var context = resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>(project);
        context.Components.Add(component);

        await context.SaveAction(project);

        var saved = JsonNode.Parse(File.ReadAllText(path));
        Assert.Equal("Velocity", saved["Properties"][0]["Name"].GetValue<string>());
        Assert.Equal(5, saved["Properties"][0]["Value"].GetValue<int>());
    }

    [Fact]
    public async Task CreatedComponent_InitializesAndSavesDraftPropertiesWithInheritedProperties()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var parent = new Component { Namespace = "Engine", ClassName = "Base", Template = new LoadableTestTemplate() };
        parent.CustomProperties.Add(new CustomProperty { Name = "Inherited", TypeName = typeof(int).FullName, DefaultValue = 3 });
        provider.AddBaseTypeComponent(parent);
        var sawDraftDuringTreeBuild = false;
        resources.Get<IHookModel>().AddHook<ComponentTreeBuiltHook>(hook =>
            sawDraftDuringTreeBuild = provider.ListAll(project).Single().CustomProperties.Count == 2);

        var template = provider.Create(project, "Player", "Game", parent, null, null, new List<CustomProperty>
        {
            new() { Name = "Health", TypeName = typeof(int).FullName, DefaultValue = 42 },
            new() { Name = "Secret", TypeName = typeof(int).FullName, DefaultValue = 7, Access = CustomPropertyAccess.Private }
        });
        var component = template.Component;
        Assert.True(sawDraftDuringTreeBuild);
        Assert.Equal(42, component.Properties.Single(property => property.Name == "Health").Value);
        Assert.Equal(3, component.Properties.Single(property => property.Name == "Inherited").Value);
        Assert.DoesNotContain(component.Properties, property => property.Name == "Secret");
        Assert.Contains(component.OveriddenProperties, property => property.Name == "Health");
        template.Code.Generate();
        Assert.Contains("public int Health", ((LoadableTestCode)template.Code).GeneratedOutput);
        Assert.Contains("private int Secret", ((LoadableTestCode)template.Code).GeneratedOutput);

        var save = resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>(project);
        await save.SaveAction(project);
        var saved = JsonNode.Parse(File.ReadAllText(provider.GetPath(project, component)));
        Assert.Equal(2, saved["CustomProperties"].AsArray().Count);
        Assert.Equal(42, saved["CustomProperties"][0]["DefaultValue"].GetValue<int>());
        save.Components.Remove(component);
        var reloaded = provider.Load(project, component.FullName);
        Assert.Equal(42, Assert.IsType<int>(reloaded.CustomProperties[0].DefaultValue));
        Assert.Equal(42, reloaded.Properties.Single(property => property.Name == "Health").Value);
        Assert.Equal(3, reloaded.Properties.Single(property => property.Name == "Inherited").Value);
        Assert.Equal(CustomPropertyAccess.Private, reloaded.CustomProperties[1].Access);
    }

    [Fact]
    public async Task GenericComponentTemplate_CreatesSavesAndReloads()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        project.IsClosing = true;
        var parent = new Component { Namespace = "Engine", ClassName = "Base", Template = new GenericTestTemplate<LoadableTestCode>() };
        provider.AddBaseTypeComponent(parent);

        var template = provider.Create(project, "Player", "Game", parent);
        Assert.IsType<GenericTestTemplate<LoadableTestCode>>(template);
        var component = template.Component;
        var save = resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>(project);
        await save.SaveAction(project);
        save.Components.Remove(component);

        var reloaded = provider.Load(project, component.FullName);
        Assert.IsType<GenericTestTemplate<LoadableTestCode>>(reloaded.Template);
        Assert.IsType<LoadableTestCode>(reloaded.Template.Code);
        Assert.IsType<GenericTestTemplate<LoadableTestCode>>(provider.CreateInstance(project, reloaded).Template);
    }

    [Fact]
    public void GenericComponentTemplate_UsesCurrentModuleAssembliesAfterReload()
    {
        var oldContext = new AssemblyLoadContext("old-template-test", isCollectible: true);
        var currentContext = new AssemblyLoadContext("current-template-test", isCollectible: true);
        try
        {
            Type TemplateType(AssemblyLoadContext context)
            {
                context.Resolving += (_, name) => name.Name == typeof(ComponentTemplate).Assembly.GetName().Name
                    ? typeof(ComponentTemplate).Assembly : null;
                var assembly = context.LoadFromAssemblyPath(typeof(FormatVersionTests).Assembly.Location);
                var generic = assembly.GetType(typeof(GenericTestTemplate<>).FullName, throwOnError: true);
                var code = assembly.GetType(typeof(LoadableTestCode).FullName, throwOnError: true);
                return generic.MakeGenericType(code);
            }

            var oldType = TemplateType(oldContext);
            var currentType = TemplateType(currentContext);
            var resources = new TestResourceModel();
            TypeDInit.Init(resources);
            var provider = resources.Get<IComponentProvider>();
            provider.Init(resources);
            provider.AddBaseTypeComponent(new Component
            {
                Namespace = "Engine",
                ClassName = "Base",
                Template = (ComponentTemplate)Activator.CreateInstance(currentType)
            });
            var resolver = provider.GetType().GetMethod("CreateTemplate", BindingFlags.Instance | BindingFlags.NonPublic);

            var resolved = (ComponentTemplate)resolver.Invoke(provider, new object[] { oldType.FullName });

            Assert.Same(currentType, resolved.GetType());
        }
        finally
        {
            currentContext.Unload();
            oldContext.Unload();
        }
    }

    [Fact]
    public void ReaddedCustomProperty_UsesCurrentTypeBeforeReadingSavedValue()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        var provider = resources.Get<IComponentProvider>();
        provider.Init(resources);
        resources.Get<IHookModel>().AddHook<ExtractPropertiesHook>(hook =>
            hook.Properties.Add(new Property
            {
                Name = "Health", Type = typeof(int), Value = 1, DeclaringTypeName = "Game.Player"
            }));
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        var path = provider.GetPath(project, "Game.Player");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonSerializer.Serialize(new ComponentDTO
        {
            ClassName = "Player",
            Namespace = "Game",
            TemplateClass = typeof(LoadableTestTemplate).FullName,
            BaseInheritedComponent = "",
            Interfaces = new List<string>(),
            Properties = new List<PropertyDTO> { new() { Name = "Health", Value = "ready" } },
            CustomProperties = new List<CustomPropertyDTO>
            {
                new() { Name = "Health", Type = typeof(string).FullName, DefaultValue = "new", Group = "Stats", Access = "Public" }
            },
            RemovedCustomProperties = new List<string> { "Health" }
        }));

        var property = Assert.Single(provider.Load(project, "Game.Player").Properties);

        Assert.Equal(typeof(string), property.Type);
        Assert.Equal("ready", property.Value);
        Assert.Equal("Stats", property.Group);
    }

    [Fact]
    public void ProjectUpgradeRunsModuleConvertersAfterBootstrapAndUpdatesLoadedProject()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var formats = resources.Get<IFormatVersionModel>();
        using var module = formats.Register("Example", new FormatVersionDefinition(FormatDocumentKind.Project, 1,
            new Dictionary<int, Action<JsonObject>> { [0] = json => json["StartScene"] = "Game.NewScene" }));
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        File.WriteAllText(project.ProjectFilePath,
            """{"ProjectName":"Game","CSSolutionPath":"Game.sln","CSProjName":"Game","StartScene":"Game.OldScene"}""");
        var components = System.IO.Path.Combine(project.ProjectTypeOPath, "components");
        Directory.CreateDirectory(components);
        var componentFile = System.IO.Path.Combine(components, "Player.component");
        File.WriteAllText(componentFile, """{"ClassName":"Player"}""");

        var upgrade = provider.GetType().GetMethod("UpgradeFormats", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True((bool)upgrade.Invoke(provider, new object[] { project, project.ProjectFilePath }));

        Assert.Equal("Game.NewScene", project.StartScene);
        Assert.Equal(1, JsonNode.Parse(File.ReadAllText(componentFile))["FormatVersions"]["TypeD"].GetValue<int>());
        Assert.Single(Directory.GetFiles(directory.Path, "*.bak"));
        Assert.Single(Directory.GetFiles(components, "*.bak"));
        Assert.False((bool)upgrade.Invoke(provider, new object[] { project, project.ProjectFilePath }));
    }

    [Fact]
    public void ProjectModuleConvertersCannotChangeDependencyBootstrapFields()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        using var module = resources.Get<IFormatVersionModel>().Register("Example", new FormatVersionDefinition(
            FormatDocumentKind.Project, 1, new Dictionary<int, Action<JsonObject>>
            {
                [0] = json => json["ProjectName"] = "Other"
            }));
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        using var directory = new TestDirectory();
        var project = CreateProject(directory.Path);
        var original = """{"ProjectName":"Game","CSSolutionPath":"Game.sln","CSProjName":"Game"}""";
        File.WriteAllText(project.ProjectFilePath, original);

        var upgrade = provider.GetType().GetMethod("UpgradeFormats", BindingFlags.Instance | BindingFlags.NonPublic);
        var error = Assert.Throws<TargetInvocationException>(() =>
            upgrade.Invoke(provider, new object[] { project, project.ProjectFilePath }));

        Assert.IsType<InvalidDataException>(error.InnerException);
        Assert.Equal(original, File.ReadAllText(project.ProjectFilePath));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.bak"));
    }

    [Fact]
    public void GeneratedFilesContainVersionsButUserFilesDoNot()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        using var module = resources.Get<IFormatVersionModel>().Register("Example", new FormatVersionDefinition(
            FormatDocumentKind.Component, 2, new Dictionary<int, Action<JsonObject>>()));
        var code = new TestCode(new Component { ClassName = "Player", Namespace = "Game" });
        typeof(Codalyzer).GetProperty(nameof(Codalyzer.Resources)).SetValue(code, resources);

        code.Generate();

        Assert.Contains("""// TypeO format versions: {"TypeD":1,"Example":2}""", code.GeneratedOutput);
        Assert.DoesNotContain("TypeO format versions:", code.UserOutput);
    }

    [Fact]
    public void ProgramCodeUsesProjectFormatVersions()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        using var module = resources.Get<IFormatVersionModel>().Register("Example", new FormatVersionDefinition(
            FormatDocumentKind.Project, 3, new Dictionary<int, Action<JsonObject>>()));
        using var directory = new TestDirectory();
        var code = new TestProgramCode();
        typeof(Codalyzer).GetProperty(nameof(Codalyzer.Resources)).SetValue(code, resources);
        typeof(Codalyzer).GetProperty(nameof(Codalyzer.Project)).SetValue(code, CreateProject(directory.Path));
        code.Init();

        code.Generate();

        Assert.Contains("""// TypeO format versions: {"TypeD":1,"Example":3}""", code.Output);
    }

    private sealed class TestCode(Component component) : ComponentTypeCode(component)
    {
        public override Type TypeOBaseType => typeof(object);
        protected override void InitClass() { }
        protected override void InitTypeDClass() { }
        public string GeneratedOutput => TypeDFile.Output.ToString();
        public string UserOutput => BaseFile.Output.ToString();
    }

    private sealed class TestTemplate : ComponentTemplate<TestCode>
    {
        public override void ChildrenFilter(FilterHelper filter) { }
    }

    public sealed class LoadableTestCode(Component component) : ComponentTypeCode(component)
    {
        public override Type TypeOBaseType => typeof(object);
        protected override void InitClass() { }
        protected override void InitTypeDClass() { }
        public string GeneratedOutput => TypeDFile.Output.ToString();
    }

    public sealed class LoadableTestTemplate : ComponentTemplate<LoadableTestCode>
    {
        public override void ChildrenFilter(FilterHelper filter) { }
    }

    public sealed class GenericTestTemplate<T> : ComponentTemplate<T> where T : ComponentTypeCode
    {
        public override void ChildrenFilter(FilterHelper filter) { }
    }

    private sealed class TestProgramCode : ProgramCode
    {
        public string Output => BaseFile.Output.ToString();
    }

    public sealed class ConversionInitializer : TypeDModuleInitializer
    {
        public override IEnumerable<FormatVersionDefinition> FormatVersions => new[]
        {
            new FormatVersionDefinition(FormatDocumentKind.Component, 1,
                new Dictionary<int, Action<JsonObject>> { [0] = _ => { } })
        };

        public override void Initializer(Project project)
        {
            Assert.Equal(1, Resources.Get<IFormatVersionModel>().GetCurrentVersions(FormatDocumentKind.Component)["LifecycleTest"]);
            if (project != null)
                throw new InvalidOperationException("Initializer failed");
        }

        public override void Uninitializer() { }
    }

    private static Project CreateProject(string directory)
    {
        var constructor = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var data = JsonSerializer.Deserialize(
            """{"ProjectName":"Game","CSSolutionPath":"Game.sln","CSProjName":"Game"}""",
            constructor.GetParameters()[1].ParameterType);
        return (Project)constructor.Invoke(new[] { directory, data });
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"TypeOFormats-{Guid.NewGuid():N}");
        public TestDirectory() => Directory.CreateDirectory(Path);
        public string File(string name) => System.IO.Path.Combine(Path, name);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
