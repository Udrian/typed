using System.Reflection;
using TypeD;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers.Interfaces;
using Module = TypeD.Models.Data.Module;

namespace TypeDTest;

public class ModuleBuildCheckTests
{
    [Fact]
    public async Task CombinedBuildCompilesModuleProjectsWithoutBuildingTests()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-combined-build-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var resources = InitializeResources();
        var model = resources.Get<IModuleModel>();
        var modules = new List<Module>();
        try
        {
            foreach (var name in new[] { "First", "Second" })
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.Combine(path, name));
                File.WriteAllText(Path.Combine(path, "typeo.json"),
                    $$"""{"name":"{{name}}","version":"1.0","project":[{"Name":"{{name}}"}]}""");
                File.WriteAllText(Path.Combine(path, name, $"{name}.csproj"),
                    """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
                modules.Add(new Module { Name = name, Version = $"{path};local" });
            }
            var testDirectory = Path.Combine(directory, "First", "FirstTest");
            Directory.CreateDirectory(testDirectory);
            File.WriteAllText(Path.Combine(testDirectory, "FirstTest.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><Target Name="Fail" BeforeTargets="Build"><Error Text="Tests must not be built"/></Target></Project>""");
            File.WriteAllText(Path.Combine(directory, "First", "typeo.json"),
                """{"name":"First","version":"1.0","project":[{"Name":"First"},{"Name":"FirstTest","type":"test"}]}""");
            File.WriteAllText(Path.Combine(directory, "First", "First.slnx"),
                """<Solution><Project Path="First/First.csproj"/><Project Path="FirstTest/FirstTest.csproj"/></Solution>""");

            var method = model.GetType().GetMethod("BuildTogether", BindingFlags.Instance | BindingFlags.NonPublic);
            var result = (Task<bool>)method.Invoke(model, new object[] { modules });

            Assert.True(await result);
            Assert.All(modules, module => Assert.True(File.Exists(Path.Combine(module.ModulePath, module.Name, "bin", "Debug", "net10.0", $"{module.Name}.dll"))));
            Assert.False(Directory.Exists(Path.Combine(testDirectory, "bin")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task BuildReportsMissingModuleOutputWhenSolutionOnlyBuildsOtherProjects()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-missing-output-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Other"));
        File.WriteAllText(Path.Combine(directory, "Other", "Other.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(directory, "Mod.slnx"),
            """<Solution><Project Path="Other/Other.csproj" /></Solution>""");
        var resources = InitializeResources();
        var log = new List<string>();
        resources.Get<ILogModel>().AttachLogOutput("test", log.Add);
        var module = new Module { Name = "Mod", Version = $"{directory};local" };
        try
        {
            Assert.False(await resources.Get<IModuleModel>().Build(module));

            Assert.Contains(log, line => line.Contains("build did not produce the expected assembly") && line.Contains("Mod.dll"));
            Assert.Contains(log, line => line.Contains("Build succeeded"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task BuildReturnsFalseWhenCompilationFailsEvenWithOldOutput()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-failed-build-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Mod", "bin", "Debug", "net10.0"));
        var resources = InitializeResources();
        var module = new Module { Name = "Mod", Version = $"{directory};local" };
        try
        {
            WriteBrokenModule(directory);
            File.WriteAllText(Path.Combine(directory, "Mod", "bin", "Debug", "net10.0", "Mod.dll"), "old output");

            Assert.False(await resources.Get<IModuleModel>().Build(module));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResolveStopsAfterFailedPreparationBeforeLoadingAnyAssemblies(bool dependenciesResolved)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-failed-resolve-{Guid.NewGuid():N}");
        var moduleDirectory = Path.Combine(directory, "Module");
        Directory.CreateDirectory(Path.Combine(moduleDirectory, "Mod"));
        WriteBrokenModule(moduleDirectory);
        var project = CreateProject(directory);
        var typer = DispatchProxy.Create<ITyperModel, TestModelProxy>();
        ((TestModelProxy)typer).Handler = (method, args) => method.Name switch
        {
            nameof(ITyperModel.ResolveGraph) => Task.FromResult(dependenciesResolved ? new List<ModuleDependency>
            {
                new ModuleDependency { Name = "Mod", Author = "Test", LocalPath = moduleDirectory },
                new ModuleDependency { Name = "Later", Author = "Test", LocalPath = Path.Combine(directory, "Later") }
            } : null),
            _ => throw new NotSupportedException(method.Name)
        };
        var resources = InitializeResources(typer);
        var updates = new List<ProgressUpdate>();
        var log = new List<string>();
        resources.Get<ILogModel>().AttachLogOutput("test", log.Add);
        try
        {
            Assert.False(await resources.Get<IModuleModel>().Resolve(project, updates.Add));

            Assert.Contains(log, line => line.Contains(dependenciesResolved
                ? "Mod failed to build" : "Could not resolve dependencies"));
            Assert.DoesNotContain(updates, update => update.Message == "Loading modules" ||
                update.SubTask?.Contains("Building Later") == true);
            Assert.DoesNotContain(updates, update => update.Message == "Modules ready");
            Assert.All(project.Modules, module =>
                Assert.Null(typeof(Module).GetProperty("Assembly", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(module)));
            var cachePath = Path.Combine(project.ProjectTypeOPath, "cache", "modules.json");
            if (dependenciesResolved)
            {
                using var cache = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cachePath));
                Assert.Null(cache.RootElement.GetProperty("BuildStamp").GetString());
            }
            else
                Assert.False(File.Exists(cachePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task BuildReportsMissingProjectTarget()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-missing-project-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var resources = InitializeResources();
        var log = new List<string>();
        resources.Get<ILogModel>().AttachLogOutput("test", log.Add);
        try
        {
            Assert.False(await resources.Get<IModuleModel>().Build(new Module { Name = "Mod", Version = $"{directory};local" }));
            Assert.Contains(log, line => line.Contains("No solution or C# project was found for module Mod") && line.Contains(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ResolveReplacesStaleSelectionWithPreparedGraph()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-stale-selection-{Guid.NewGuid():N}");
        var moduleDirectory = Path.Combine(directory, "Module");
        Directory.CreateDirectory(Path.Combine(moduleDirectory, "Mod"));
        WriteBrokenModule(moduleDirectory);
        var project = CreateProject(directory);
        var cachePath = Path.Combine(project.ProjectTypeOPath, "cache", "modules.json");
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
        File.WriteAllText(cachePath, """{"ResolveStamp":"old","Modules":[{"Name":"Mod","Author":"Test","Version":"1.0"}]}""");
        var prepared = false;
        var typer = DispatchProxy.Create<ITyperModel, TestModelProxy>();
        ((TestModelProxy)typer).Handler = (method, args) =>
        {
            Assert.Equal(nameof(ITyperModel.ResolveGraph), method.Name);
            prepared = true;
            return Task.FromResult(new List<ModuleDependency>
            {
                new ModuleDependency { Name = "Mod", Author = "Test", LocalPath = moduleDirectory },
                new ModuleDependency { Name = "TypeD", Author = "Udrian", Version = "2.0", Tags = new List<string> { "test" } }
            });
        };
        var resources = InitializeResources(typer);
        try
        {
            Assert.False(await resources.Get<IModuleModel>().Resolve(project));
            Assert.True(prepared);
            using var cache = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cachePath));
            Assert.Equal($"{moduleDirectory};local", cache.RootElement.GetProperty("Modules")[0].GetProperty("Version").GetString());
            Assert.Equal("2.0", cache.RootElement.GetProperty("AuxiliaryModules")[0].GetProperty("Version").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, cache.RootElement.GetProperty("BuildStamp").ValueKind);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ProjectLoadStartsWatchingOnlyAfterSuccessfulPreparation(bool modulesReady, bool componentTreeFails)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-opening-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var previousDirectory = Environment.CurrentDirectory;
        var projectPath = Path.Combine(directory, "Example.typeo");
        File.WriteAllText(projectPath, """
            {"ProjectName":"Example","CSProjName":"Example","CSSolutionPath":"Example.sln","FormatVersions":{"TypeD":1}}
            """);
        var calls = new List<string>();
        var projects = DispatchProxy.Create<IProjectModel, TestModelProxy>();
        ((TestModelProxy)projects).Handler = (method, args) =>
        {
            calls.Add(method.Name);
            if (method.Name == nameof(IProjectModel.BuildComponentTree) && componentTreeFails)
                throw new InvalidDataException("Invalid component");
            return method.Name == nameof(IProjectModel.LoadAssembly) ? true : null;
        };
        var modules = DispatchProxy.Create<IModuleModel, TestModelProxy>();
        ((TestModelProxy)modules).Handler = (method, args) =>
        {
            Assert.Equal(nameof(IModuleModel.Resolve), method.Name);
            Assert.DoesNotContain(nameof(IProjectModel.StartWatching), calls);
            return Task.FromResult(modulesReady);
        };
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Remove("ProjectModel");
        resources.Add(projects);
        resources.Remove("ModuleModel");
        resources.Add(modules);
        resources.Get<ISettingModel>().Init(resources);
        resources.Get<IRestoreModel>().AddRestoreMethod(_ =>
            Assert.DoesNotContain(nameof(IProjectModel.StartWatching), calls));
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        try
        {
            Project initialized = null;
            Action<Project> captureProject = project =>
            {
                Assert.True(project.IsPartiallyLoaded);
                Assert.DoesNotContain(nameof(IProjectModel.StartWatching), calls);
                initialized = project;
            };
            if (modulesReady && !componentTreeFails)
            {
                var loaded = await provider.Load(projectPath, _ => { }, false, null, captureProject);

                Assert.NotNull(loaded);
                Assert.Same(initialized, loaded);
                Assert.False(loaded.IsPartiallyLoaded);
                Assert.Equal(new[]
                {
                    nameof(IProjectModel.LoadAssembly),
                    nameof(IProjectModel.BuildComponentTree),
                    nameof(IProjectModel.StartWatching)
                }, calls);
            }
            else if (!modulesReady)
            {
                var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.Load(projectPath, _ => { }, false, null, captureProject));

                Assert.Contains("Could not resolve or build project modules", failure.Message);
                Assert.NotNull(initialized);
                Assert.True(initialized.IsPartiallyLoaded);
                Assert.DoesNotContain(nameof(IProjectModel.StartWatching), calls);
                Assert.DoesNotContain(nameof(IProjectModel.LoadAssembly), calls);
                Assert.DoesNotContain(nameof(IProjectModel.BuildComponentTree), calls);
            }
            else
            {
                var failure = await Assert.ThrowsAsync<InvalidDataException>(() => provider.Load(projectPath, _ => { }, false, null, captureProject));

                Assert.Equal("Invalid component", failure.Message);
                Assert.NotNull(initialized);
                Assert.True(initialized.IsPartiallyLoaded);
                Assert.Contains(nameof(IProjectModel.BuildComponentTree), calls);
                Assert.DoesNotContain(nameof(IProjectModel.StartWatching), calls);
            }
        }
        finally
        {
            Environment.CurrentDirectory = previousDirectory;
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfigurationOnlyModuleChangesDoNotResolveBuildOrInitializeTheProject(bool changed)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-module-configuration-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var projectPath = Path.Combine(directory, "Example.typeo");
        const string projectJson = """
            {"ProjectName":"Example","CSProjName":"Example","CSSolutionPath":"Example.sln","FormatVersions":{"TypeD":1}}
            """;
        File.WriteAllText(projectPath, projectJson);
        var calls = new List<string>();
        var typer = DispatchProxy.Create<ITyperModel, TestModelProxy>();
        ((TestModelProxy)typer).Handler = (method, args) =>
        {
            calls.Add(method.Name);
            if (method.Name == nameof(ITyperModel.GetModuleTypeO))
                return Task.FromResult<ModuleTypeO>(null);
            if (method.Name == nameof(ITyperModel.CreateModule))
            {
                Assert.Equal("Mod", args[0]);
                Assert.Equal(directory, args[1]);
                return Task.FromResult(changed);
            }
            Assert.Equal(directory, args[0]);
            switch (method.Name)
            {
                case nameof(ITyperModel.ListDependencies):
                    return Task.FromResult<IEnumerable<ModuleDependency>>(new[]
                    {
                        new ModuleDependency { Name = "Mod", Author = "Test", Version = "1.0.0" }
                    });
                case nameof(ITyperModel.AddDependency):
                case nameof(ITyperModel.UpdateDependency):
                case nameof(ITyperModel.RemoveDependency):
                case nameof(ITyperModel.AddOverride):
                case nameof(ITyperModel.RemoveOverride):
                    return Task.FromResult(changed);
                default:
                    throw new InvalidOperationException($"Unexpected project activation: {method.Name}");
            }
        };
        var resources = InitializeResources(typer);
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        var previousDirectory = Environment.CurrentDirectory;
        try
        {
            var project = provider.ReadConfiguration(projectPath);
            var modules = resources.Get<IModuleModel>();
            Assert.Equal(changed, await modules.Add(project, "Test", "Mod", "1.0.0"));
            Assert.Equal(changed, await modules.Update(project, "Mod", "2.0.0"));
            Assert.Equal(changed, await modules.UseLocal(project, "Mod", Path.Combine(directory, "local")));
            Assert.Equal(changed, await modules.UseReleased(project, "Mod"));
            Assert.Equal(changed, await modules.Remove(project, "Mod"));
            Assert.Equal(changed, await modules.AddLocal(project, "Author", "Mod", "1.0.0", Path.Combine(directory, "local")));
            Assert.Equal(changed, await modules.CreateLocal(project, "Author", "Mod", directory));

            Assert.Contains(nameof(ITyperModel.AddDependency), calls);
            Assert.Contains(nameof(ITyperModel.UpdateDependency), calls);
            Assert.Contains(nameof(ITyperModel.RemoveDependency), calls);
            Assert.Contains(nameof(ITyperModel.AddOverride), calls);
            Assert.Contains(nameof(ITyperModel.RemoveOverride), calls);
            Assert.Contains(nameof(ITyperModel.CreateModule), calls);
            Assert.DoesNotContain(nameof(ITyperModel.Resolve), calls);
            Assert.Empty(project.Modules);
            Assert.Null(project.Assembly);
            Assert.Equal(previousDirectory, Environment.CurrentDirectory);
            Assert.False(Directory.Exists(project.ProjectTypeOPath));
            Assert.Equal(projectJson, File.ReadAllText(projectPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfigurationOnlyLocalDependencyUpdateUsesTheProjectRelativeOverride(bool changed)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-local-configuration-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var projectPath = Path.Combine(directory, "Example.typeo");
        File.WriteAllText(projectPath, """{"ProjectName":"Example"}""");
        var calls = new List<string>();
        var typer = DispatchProxy.Create<ITyperModel, TestModelProxy>();
        ((TestModelProxy)typer).Handler = (method, args) =>
        {
            calls.Add(method.Name);
            if (method.Name == nameof(ITyperModel.ListDependencies))
            {
                Assert.Equal(directory, args[0]);
                return Task.FromResult<IEnumerable<ModuleDependency>>(new[]
                {
                    new ModuleDependency { Name = "Mod", LocalPath = "local" }
                });
            }
            Assert.Equal(nameof(ITyperModel.UpdateDependency), method.Name);
            Assert.Equal(Path.Combine(directory, "local"), args[0]);
            return Task.FromResult(changed);
        };
        var resources = InitializeResources(typer);
        var provider = resources.Get<IProjectProvider>();
        provider.Init(resources);
        try
        {
            var project = provider.ReadConfiguration(projectPath);

            Assert.Equal(changed, await resources.Get<IModuleModel>().UpdateLocal(project, "Mod"));
            Assert.Equal(new[] { nameof(ITyperModel.ListDependencies), nameof(ITyperModel.UpdateDependency) }, calls);
            Assert.Empty(project.Modules);
            Assert.False(Directory.Exists(project.ProjectTypeOPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void IsBuiltRequiresThePackageAssembliesNextToTheModuleAssembly()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"TypeD-built-{Guid.NewGuid():N}");
        var output = Path.Combine(directory, "Mod", "bin", "Debug", "net10.0");
        Directory.CreateDirectory(output);
        try
        {
            var module = new Module { Name = "Mod", Version = $"{directory};local" };
            File.WriteAllText(Path.Combine(output, "Mod.dll"), "");

            // Without a deps file only the module assembly is required
            Assert.True(IsBuilt(module));

            File.WriteAllText(Path.Combine(output, "Mod.deps.json"), """
                {
                  "targets": {
                    ".NETCoreApp,Version=v10.0": {
                      "Mod/1.0.0": { "runtime": { "Mod.dll": {} } },
                      "Pkg/1.0.0": { "runtime": { "lib/net10.0/Pkg.dll": {}, "lib/net10.0/_._": {} } },
                      "Other/2.0.0": { "compile": { "lib/net10.0/Other.dll": {} } }
                    }
                  },
                  "libraries": {
                    "Mod/1.0.0": { "type": "project" },
                    "Pkg/1.0.0": { "type": "package" },
                    "Other/2.0.0": { "type": "package" }
                  }
                }
                """);

            // A build outside the editor leaves the NuGet assemblies out of the output, so the module is not built
            Assert.False(IsBuilt(module));

            File.WriteAllText(Path.Combine(output, "Pkg.dll"), "");
            Assert.True(IsBuilt(module));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static bool IsBuilt(Module module)
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        var model = resources.Get<IModuleModel>();
        var method = model.GetType().GetMethod("IsBuilt", BindingFlags.Instance | BindingFlags.NonPublic);
        return (bool)method.Invoke(model, new object[] { module });
    }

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
        return resources;
    }

    private static void WriteBrokenModule(string directory)
    {
        File.WriteAllText(Path.Combine(directory, "Mod", "Mod.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(directory, "Mod", "Broken.cs"), "namespace Mod; public class Broken { int }");
    }

    private static Project CreateProject(string directory)
    {
        var constructor = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var dtoType = constructor.GetParameters()[1].ParameterType;
        var dto = Activator.CreateInstance(dtoType);
        dtoType.GetProperty("ProjectName").SetValue(dto, "Example");
        dtoType.GetProperty("CSProjName").SetValue(dto, "Example");
        dtoType.GetProperty("CSSolutionPath").SetValue(dto, "Example.sln");
        return (Project)constructor.Invoke(new object[] { directory, dto });
    }

    public class TestModelProxy : DispatchProxy
    {
        public Func<MethodInfo, object[], object> Handler { get; set; }

        protected override object Invoke(MethodInfo targetMethod, object[] args) => Handler(targetMethod, args);
    }
}
