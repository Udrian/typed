using System.Reflection;
using TypeD;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Interfaces;

namespace TypeDTest;

public class ProjectBuildTests
{
    [Fact]
    public async Task Build_CopiesProjectContentForStandaloneGameAndKeepsConfiguration()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-content-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Example"));
        Directory.CreateDirectory(Path.Combine(directory, "content", "images"));
        var project = CreateProject(directory);
        var (model, hooks) = InitializeModels();
        BuildStatusChangedHook completed = null;
        hooks.AddHook<BuildStatusChangedHook>(hook => { if (hook.IsComplete) completed = hook; });

        try
        {
            File.WriteAllText(project.ProjectCSProjPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(directory, "Example", "Program.cs"), """
                var content = System.IO.Path.Combine(System.AppContext.BaseDirectory, "content");
                var text = System.IO.File.ReadAllText(System.IO.Path.Combine(content, "images", "texture.png"));
                var result = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "result.txt");
                System.IO.File.WriteAllText(result + ".tmp", text);
                System.IO.File.Move(result + ".tmp", result);
                """);
            var texture = Path.Combine(directory, "content", "images", "texture.png");
            File.WriteAllText(texture, "first");
            File.WriteAllText(Path.Combine(directory, "content", "font.ttf"), "font");
            var modulePath = Path.Combine(directory, "module");
            var shader = Path.Combine(modulePath, "Mod", "Shaders", "shader.frag");
            Directory.CreateDirectory(Path.GetDirectoryName(shader));
            File.WriteAllText(shader, "shader");
            var typeO = (ModuleTypeO)Activator.CreateInstance(typeof(ModuleTypeO), nonPublic: true);
            typeO.Externals = new List<string> { "Shaders/shader.frag" };
            var module = new TypeD.Models.Data.Module { Name = "Mod", Version = $"{modulePath};local" };
            typeof(TypeD.Models.Data.Module).GetProperty(nameof(TypeD.Models.Data.Module.TypeO)).SetValue(module, typeO);
            project.Modules.Add(module);

            Assert.True(await model.Build(project), string.Join(Environment.NewLine, completed?.Errors ?? []));
            Assert.Equal("shader", File.ReadAllText(Path.Combine(project.ProjectBuildOutputPath, "Shaders", "shader.frag")));
            Assert.False(Directory.Exists(Path.Combine(directory, "Shaders")));
            var outputContent = Path.Combine(project.ProjectBuildOutputPath, "content");
            Assert.Equal("first", File.ReadAllText(Path.Combine(outputContent, "images", "texture.png")));
            Assert.Equal("font", File.ReadAllText(Path.Combine(outputContent, "font.ttf")));
            var configuredProject = File.ReadAllText(project.ProjectCSProjPath);

            File.WriteAllText(texture, "updated");
            File.SetLastWriteTimeUtc(texture, DateTime.UtcNow.AddSeconds(5));
            File.WriteAllText(shader, "updated shader");
            File.SetLastWriteTimeUtc(shader, DateTime.UtcNow.AddSeconds(5));
            File.WriteAllText(Path.Combine(directory, "content", "new-file"), "new");
            Assert.True(await model.Build(project), string.Join(Environment.NewLine, completed?.Errors ?? []));
            Assert.Equal(configuredProject, File.ReadAllText(project.ProjectCSProjPath));
            Assert.Equal("updated", File.ReadAllText(Path.Combine(outputContent, "images", "texture.png")));
            Assert.Equal("updated shader", File.ReadAllText(Path.Combine(project.ProjectBuildOutputPath, "Shaders", "shader.frag")));
            Assert.Equal("new", File.ReadAllText(Path.Combine(outputContent, "new-file")));

            File.WriteAllText(texture, "changed after build");
            File.WriteAllText(Path.Combine(directory, "content", "added-after-build"), "new");
            model.Run(project);
            var resultPath = Path.Combine(directory, "result.txt");
            for (var i = 0; i < 100 && !File.Exists(resultPath); i++)
                await Task.Delay(100);
            Assert.True(File.Exists(resultPath), "The game did not write its result.");
            Assert.Equal("changed after build", File.ReadAllText(resultPath));
            Assert.Equal("new", File.ReadAllText(Path.Combine(outputContent, "added-after-build")));
            await Task.Delay(100);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Build_ProducesLoadableOutputWithoutSolutionOutputWarning(bool includeSolution)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-build-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Example"));
        Directory.CreateDirectory(Path.Combine(directory, "Dependency"));
        var (model, hooks) = InitializeModels();
        var project = CreateProject(directory);
        BuildStatusChangedHook completed = null;
        hooks.AddHook<BuildStatusChangedHook>(hook =>
        {
            if (hook.IsComplete)
                completed = hook;
        });

        try
        {
            File.WriteAllText(project.ProjectCSProjPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <OutputType>Exe</OutputType>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\Dependency\Dependency.csproj" />
                  </ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(directory, "Example", "Program.cs"),
                "System.Console.WriteLine(Dependency.Value.Text);");
            File.WriteAllText(Path.Combine(directory, "Dependency", "Dependency.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(directory, "Dependency", "Value.cs"),
                """namespace Dependency; public static class Value { public const string Text = "Hello"; }""");
            if (includeSolution)
            {
                File.WriteAllText(Path.Combine(directory, "Example.slnx"), """
                    <Solution>
                      <Project Path="Example/Example.csproj" />
                      <Project Path="Dependency/Dependency.csproj" />
                    </Solution>
                    """);
            }

            var succeeded = await model.Build(project);

            Assert.NotNull(completed);
            Assert.True(succeeded, string.Join(Environment.NewLine, completed.Errors.Select(error => error.Message)));
            Assert.True(completed.Succeeded);
            Assert.Empty(completed.Warnings);
            Assert.NotNull(project.Assembly);
            foreach (var file in new[] { "Example.dll", "Example.exe", "Example.deps.json", "Example.runtimeconfig.json", "Dependency.dll" })
                Assert.True(File.Exists(Path.Combine(project.ProjectBuildOutputPath, file)), $"Missing output: {file}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Build_ReportsMissingProjectFile()
    {
        var (model, hooks) = InitializeModels();
        var project = CreateProject(Path.Combine(Path.GetTempPath(), $"TypeD-missing-{Guid.NewGuid():N}"));
        BuildStatusChangedHook completed = null;
        hooks.AddHook<BuildStatusChangedHook>(hook => completed = hook);

        Assert.False(await model.Build(project));

        Assert.True(completed.IsComplete);
        Assert.False(completed.Succeeded);
        Assert.Contains(project.ProjectCSProjPath, Assert.Single(completed.Errors).Message);
    }

    [Fact]
    public async Task Build_RebuildsAndReloadsChangedModuleAndAttributesIssues()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-modules-{Guid.NewGuid():N}");
        var resources = InitializeResources();
        var model = resources.Get<IProjectModel>();
        var hooks = resources.Get<IHookModel>();
        var (project, module) = CreateProjectWithModule(directory);
        var updates = new List<BuildStatusChangedHook>();
        var stopped = false;
        var started = false;
        hooks.AddHook<BuildStatusChangedHook>(hook => { lock (updates) updates.Add(hook); });
        hooks.AddHook<GameStopHook>(_ => stopped = true);
        hooks.AddHook<GameStartHook>(_ => started = true);

        try
        {
            var succeeded = await model.Build(project, new[] { module });

            var completed = updates.Last();
            Assert.True(succeeded, string.Join(Environment.NewLine, completed.Errors));
            Assert.True(completed.IsComplete);

            // Each warning is reported once and tagged with the project it comes from
            var moduleWarning = Assert.Single(completed.Warnings, w => w.Message.Contains("module warning"));
            Assert.True(moduleWarning.IsModuleIssue);
            Assert.Equal("Mod", moduleWarning.Source);
            Assert.DoesNotContain("[", moduleWarning.Message);
            var gameWarning = Assert.Single(completed.Warnings, w => w.Message.Contains("game warning"));
            Assert.False(gameWarning.IsModuleIssue);
            Assert.Equal("Example", gameWarning.Source);

            // The progress moves forward through the module build, the game build and the reload
            var progress = updates.Where(u => u.IsBuilding).ToList();
            Assert.Contains(progress, u => u.Status == "Building module Mod" && u.SubTask != null);
            Assert.Contains(progress, u => u.Status == "Building Example");
            Assert.Contains(progress, u => u.Status == "Reloading modules");
            Assert.Equal(progress.Select(u => u.Progress).OrderBy(p => p), progress.Select(u => u.Progress));

            // The module is loaded from memory, so its file stays free to be rebuilt
            Assert.NotNull(LoadedAssembly(module));
            Assert.NotNull(project.Assembly);
            Assert.True(stopped);
            Assert.True(started);
            var moduleDll = Directory.GetFiles(Path.Combine(directory, "Mod", "Mod", "bin"), "Mod.dll", SearchOption.AllDirectories).Single();
            using (File.Open(moduleDll, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

            // The game binds to the reloaded module
            var firstModuleAssembly = LoadedAssembly(module);
            Assert.True(await model.Build(project, new[] { module }));
            Assert.NotSame(firstModuleAssembly, LoadedAssembly(module));
            var gameValue = project.Assembly.GetType("Example.Game").GetMethod("Value").Invoke(null, null);
            Assert.Equal("Hello", gameValue);
            Assert.Same(LoadedAssembly(module), project.Assembly.GetType("Example.Game").GetMethod("ModuleAssembly").Invoke(null, null));
        }
        finally
        {
            foreach (var loaded in project.Modules)
                resources.Get<IModuleModel>().UnloadAssembly(loaded);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Build_StopsWhenChangedModuleFailsToBuild()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-modules-{Guid.NewGuid():N}");
        var resources = InitializeResources();
        var model = resources.Get<IProjectModel>();
        var (project, module) = CreateProjectWithModule(directory);
        File.WriteAllText(Path.Combine(directory, "Mod", "Mod", "Broken.cs"), "namespace Mod; public class Broken { int }");
        BuildStatusChangedHook completed = null;
        resources.Get<IHookModel>().AddHook<BuildStatusChangedHook>(hook => { if (hook.IsComplete) completed = hook; });

        try
        {
            Assert.False(await model.Build(project, new[] { module }));

            Assert.Equal("Build failed in module Mod", completed.Status);
            Assert.NotEmpty(completed.Errors);
            Assert.All(completed.Errors, error => Assert.True(error.IsModuleIssue && error.Source == "Mod", error.ToString()));
            Assert.Null(project.Assembly);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Build_ResolvesDependenciesBeforeBuildingModulesAndGame(bool includeCache)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-resolve-{Guid.NewGuid():N}");
        var (project, module) = CreateProjectWithModule(directory);
        File.WriteAllText(Path.Combine(project.Location, "typeo.json"), "{}");
        var cachePath = Path.Combine(project.ProjectTypeOPath, "cache", "modules.json");
        if (includeCache)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
            File.WriteAllText(cachePath, """{"Modules":[{"Author":"Example","Name":"Core","Version":"2.0"}]}""");
        }

        var selectedDirectory = Path.Combine(directory, "Core", "2.0");
        Directory.CreateDirectory(selectedDirectory);
        var selectedProject = Path.Combine(selectedDirectory, "Core.csproj");
        var staleProject = Path.Combine(directory, "Core", "1.0", "Core.csproj");
        File.WriteAllText(selectedProject, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <Target Name="CheckPreparedDependencies" BeforeTargets="PrepareForBuild">
                <Error Condition="'$(TypeODependenciesResolved)' != 'true'" Text="Dependencies were not prepared before compilation." />
              </Target>
            </Project>
            """);
        File.WriteAllText(Path.Combine(selectedDirectory, "Value.cs"),
            """namespace Core; public static class Value { public static string Version => "2.0"; }""");
        var moduleProject = Path.Combine(directory, "Mod", "Mod", "Mod.csproj");
        File.WriteAllText(moduleProject, File.ReadAllText(moduleProject).Replace("</Project>",
            $"""<ItemGroup><ProjectReference Include="{staleProject}" /></ItemGroup></Project>"""));
        File.WriteAllText(Path.Combine(directory, "Mod", "Mod", "Value.cs"),
            "namespace Mod; public static class Value { public static string Text() => Core.Value.Version; }");

        var typer = DispatchProxy.Create<ITyperModel, ResolvingTyperProxy>();
        var resolved = false;
        ((ResolvingTyperProxy)typer).ResolveDependencies = (path, resolvedModulesPath, output) =>
        {
            Assert.Equal(project.Location, path);
            Assert.Equal(includeCache ? cachePath : null, resolvedModulesPath);
            Assert.False(Directory.Exists(Path.Combine(directory, "Mod", "Mod", "bin")));
            File.WriteAllText(moduleProject, File.ReadAllText(moduleProject).Replace(staleProject, selectedProject));
            resolved = true;
            return Task.FromResult(true);
        };
        var resources = InitializeResources(typer);
        var updates = new List<BuildStatusChangedHook>();
        resources.Get<IHookModel>().AddHook<BuildStatusChangedHook>(updates.Add);

        try
        {
            Assert.True(await resources.Get<IProjectModel>().Build(project, new[] { module }),
                string.Join(Environment.NewLine, updates.Last().Errors));

            Assert.True(resolved);
            Assert.Equal("Resolving dependencies", updates.First().Status);
            Assert.Equal("2.0", project.Assembly.GetType("Example.Game").GetMethod("Value").Invoke(null, null));
            Assert.Contains(selectedProject, File.ReadAllText(moduleProject));
            var progress = updates.Where(update => update.IsBuilding).Select(update => update.Progress).ToList();
            Assert.Equal(progress.OrderBy(value => value), progress);
        }
        finally
        {
            resources.Get<IModuleModel>().UnloadAssembly(module);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Build_StopsBeforeCompilingWhenDependencyResolutionFails(bool reportDiagnostic)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-resolve-{Guid.NewGuid():N}");
        var (project, module) = CreateProjectWithModule(directory);
        File.WriteAllText(Path.Combine(project.Location, "typeo.json"), "{}");
        var typer = DispatchProxy.Create<ITyperModel, ResolvingTyperProxy>();
        ((ResolvingTyperProxy)typer).ResolveDependencies = (path, resolvedModulesPath, output) =>
        {
            if (reportDiagnostic)
                output("error TYPER001: Conflicting module versions");
            return Task.FromResult(false);
        };
        var resources = InitializeResources(typer);
        var updates = new List<BuildStatusChangedHook>();
        resources.Get<IHookModel>().AddHook<BuildStatusChangedHook>(updates.Add);

        try
        {
            Assert.False(await resources.Get<IProjectModel>().Build(project, new[] { module }));

            var completed = updates.Last();
            Assert.True(completed.IsComplete);
            Assert.False(completed.Succeeded);
            Assert.Equal("Dependency resolution failed", completed.Status);
            var error = Assert.Single(completed.Errors);
            Assert.Equal(reportDiagnostic ? "Conflicting module versions" : "Could not resolve project module dependencies.", error.Message);
            Assert.DoesNotContain(updates, update => update.Status.StartsWith("Building "));
            Assert.False(Directory.Exists(Path.Combine(directory, "Mod", "Mod", "bin")));
            Assert.False(Directory.Exists(project.ProjectBuildOutputPath));
            Assert.Null(project.Assembly);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TyperDiscovery_PrefersTopLevelCheckoutUnlessExplicitlyConfigured(bool configureNestedCheckout)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-typer-{Guid.NewGuid():N}");
        var mainTyper = Path.Combine(directory, "typer");
        var nestedTyper = Path.Combine(directory, "editor", "typer");
        Directory.CreateDirectory(mainTyper);
        Directory.CreateDirectory(nestedTyper);
        File.WriteAllText(Path.Combine(mainTyper, "typer.py"), "");
        File.WriteAllText(Path.Combine(nestedTyper, "typer.py"), "");
        var resources = InitializeResources();

        try
        {
            var findTyper = resources.Get<ITyperModel>().GetType().GetMethod("FindTyper", BindingFlags.Static | BindingFlags.NonPublic);
            var script = findTyper.Invoke(null, new object[]
            {
                Path.Combine(directory, "editor", "bin"),
                configureNestedCheckout ? nestedTyper : null
            });

            Assert.Equal(Path.Combine(configureNestedCheckout ? nestedTyper : mainTyper, "typer.py"), script);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Watching_RebuildsModuleWhenItsSourceChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-modules-{Guid.NewGuid():N}");
        var resources = InitializeResources();
        var model = resources.Get<IProjectModel>();
        var (project, module) = CreateProjectWithModule(directory);
        var moduleBuilt = new TaskCompletionSource<BuildStatusChangedHook>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sawModuleStep = false;
        resources.Get<IHookModel>().AddHook<BuildStatusChangedHook>(hook =>
        {
            if (hook.IsBuilding && hook.Status == "Building module Mod")
                sawModuleStep = true;
            if (hook.IsComplete && sawModuleStep)
                moduleBuilt.TrySetResult(hook);
        });

        model.StartWatching(project);
        try
        {
            File.AppendAllText(Path.Combine(directory, "Mod", "Mod", "Value.cs"), Environment.NewLine + "// changed");

            var completed = await moduleBuilt.Task.WaitAsync(TimeSpan.FromMinutes(2));
            Assert.True(completed.Succeeded, string.Join(Environment.NewLine, completed.Errors));
            Assert.NotNull(LoadedAssembly(module));
        }
        finally
        {
            model.StopWatching(project);
            foreach (var loaded in project.Modules)
                resources.Get<IModuleModel>().UnloadAssembly(loaded);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Watching_RebuildsAfterAtomicSourceReplacement()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-watch-source-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Example"));
        var project = CreateProject(directory);
        var resources = InitializeResources();
        var model = resources.Get<IProjectModel>();
        var source = Path.Combine(directory, "Example", "Component.cs");
        File.WriteAllText(project.ProjectCSProjPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(source, "public static class Component { public static string Value() => \"old\"; }");
        var completed = new TaskCompletionSource<BuildStatusChangedHook>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Assert.True(await model.Build(project));
            Assert.Equal("old", project.Assembly.GetType("Component").GetMethod("Value").Invoke(null, null));
            resources.Get<IHookModel>().AddHook<BuildStatusChangedHook>(hook =>
            {
                if (hook.IsComplete)
                    completed.TrySetResult(hook);
            });
            model.StartWatching(project);
            var replacement = Path.Combine(directory, "Example", "replacement.tmp");
            File.WriteAllText(replacement, "public static class Component { public static string Value() => \"new\"; }");
            File.Replace(replacement, source, null);

            var result = await completed.Task.WaitAsync(TimeSpan.FromMinutes(2));
            Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
            Assert.Equal("new", project.Assembly.GetType("Component").GetMethod("Value").Invoke(null, null));
        }
        finally
        {
            model.StopWatching(project);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Watching_CoalescesChangesWhileBuildIsRunning()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-watch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var project = CreateProject(directory);
        var resources = InitializeResources();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Func<Project, IReadOnlyList<TypeD.Models.Data.Module>, Task> build = async (_, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task;
            }
            else
            {
                secondStarted.TrySetResult();
                await releaseSecond.Task;
            }
        };
        var type = typeof(TypeDInit).Assembly.GetType("TypeD.Models.ProjectWatch", true);
        var watch = (IDisposable)Activator.CreateInstance(type, project, build, resources.Get<ILogModel>());
        var changed = type.GetMethod("SourceChanged");
        var debounce = type.GetMethod("OnDebounceElapsed", BindingFlags.Instance | BindingFlags.NonPublic);
        try
        {
            void Change()
            {
                changed.Invoke(watch, new object[] { Path.Combine(directory, "Example.cs") });
                debounce.Invoke(watch, new object[] { null });
            }
            Change();
            await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Change();
            Change();
            Change();
            Assert.Equal(1, calls);
            releaseFirst.TrySetResult();
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(2, calls);
            releaseSecond.TrySetResult();
        }
        finally
        {
            releaseFirst.TrySetResult();
            releaseSecond.TrySetResult();
            watch.Dispose();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static (Project Project, TypeD.Models.Data.Module Module) CreateProjectWithModule(string directory)
    {
        var moduleDirectory = Path.Combine(directory, "Mod");
        Directory.CreateDirectory(Path.Combine(moduleDirectory, "Mod"));
        Directory.CreateDirectory(Path.Combine(directory, "Game", "Example"));
        var project = CreateProject(Path.Combine(directory, "Game"));
        var module = new TypeD.Models.Data.Module { Name = "Mod", Version = $"{moduleDirectory};local" };
        project.Modules.Add(module);

        File.WriteAllText(Path.Combine(moduleDirectory, "Mod", "Mod.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(moduleDirectory, "Mod", "Value.cs"),
            "namespace Mod; public static class Value { public static string Text() => \"Hello\"; }\n#warning module warning");
        File.WriteAllText(project.ProjectCSProjPath, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <OutputType>Library</OutputType>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(moduleDirectory, "Mod", "Mod.csproj")}" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(directory, "Game", "Example", "Game.cs"), """
            namespace Example;
            public static class Game
            {
                public static string Value() => Mod.Value.Text();
                public static System.Reflection.Assembly ModuleAssembly() => typeof(Mod.Value).Assembly;
            }
            #warning game warning
            """);
        return (project, module);
    }

    private static System.Reflection.Assembly LoadedAssembly(TypeD.Models.Data.Module module) =>
        (System.Reflection.Assembly)typeof(TypeD.Models.Data.Module)
            .GetProperty("Assembly", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(module);

    private static TestResourceModel InitializeResources(ITyperModel typer = null)
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        if (typer != null)
        {
            resources.Remove("TyperModel");
            resources.Add(typer);
        }
        resources.Get<IModuleModel>().Init(resources);
        resources.Get<IProjectModel>().Init(resources);
        return resources;
    }

    private static (IProjectModel Model, IHookModel Hooks) InitializeModels()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var model = resources.Get<IProjectModel>();
        model.Init(resources);
        return (model, resources.Get<IHookModel>());
    }

    private static Project CreateProject(string directory)
    {
        var constructor = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var dtoType = constructor.GetParameters()[1].ParameterType;
        var dto = Activator.CreateInstance(dtoType);
        dtoType.GetProperty("ProjectName").SetValue(dto, "Example");
        dtoType.GetProperty("CSProjName").SetValue(dto, "Example");
        dtoType.GetProperty("CSSolutionPath").SetValue(dto, "Example.sln");
        return (Project)constructor.Invoke(new[] { directory, dto });
    }

    public class ResolvingTyperProxy : DispatchProxy
    {
        public Func<string, string, Action<string>, Task<bool>> ResolveDependencies { get; set; }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod.Name == nameof(ITyperModel.Resolve) && args.Length == 3)
                return ResolveDependencies((string)args[0], (string)args[1], (Action<string>)args[2]);
            throw new NotSupportedException(targetMethod.Name);
        }
    }
}
