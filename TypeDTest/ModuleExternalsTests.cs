using System.Reflection;
using TypeD;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using Module = TypeD.Models.Data.Module;

namespace TypeDTest;

public class ModuleExternalsTests
{
    [Fact]
    public void CopyExternals_CopiesGameAndDevExternalsOutsideTheProjectRoot()
    {
        using var fixture = new ExternalsFixture();
        fixture.ModuleFile(Path.Combine("Mod", "Shaders", "shader.frag"), "frag");
        fixture.ModuleFile(Path.Combine("DevMod", "Assets", "Icons", "tool.svg"), "icon");
        fixture.ModuleFile(Path.Combine("DevMod", "Assets", "Icons", "Sub", "nested.svg"), "nested");
        fixture.ModuleFile(Path.Combine("Mod", "Mock", "texture.png"), "test-only");
        fixture.ModuleFile(Path.Combine("Mod", "Docs", "readme.md"), "other-tag");

        fixture.CopyExternals("Shaders/shader.frag", "Assets/Icons/**;dev", "Mock/texture.png;test", "Docs/readme.md;custom");

        Assert.Equal("frag", fixture.BuildContent(Path.Combine("Shaders", "shader.frag")));
        Assert.Equal("icon", fixture.EditorContent(Path.Combine("Assets", "Icons", "tool.svg")));
        Assert.Equal("nested", fixture.EditorContent(Path.Combine("Assets", "Icons", "Sub", "nested.svg")));
        Assert.False(Directory.Exists(Path.Combine(fixture.ProjectPath, "Shaders")));
        Assert.False(Directory.Exists(Path.Combine(fixture.ProjectPath, "Assets")));
        Assert.False(File.Exists(Path.Combine(fixture.ProjectPath, "Mock", "texture.png")));
        Assert.False(File.Exists(Path.Combine(fixture.ProjectPath, "Docs", "readme.md")));
    }

    [Fact]
    public void CopyExternals_UsesTheModuleFileEvenWhenTheOutputIsNewer()
    {
        using var fixture = new ExternalsFixture();
        var source = fixture.ModuleFile(Path.Combine("Mod", "Shaders", "shader.frag"), "new");

        var stale = fixture.BuildFile(Path.Combine("Shaders", "shader.frag"), "stale");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddHours(-1));
        fixture.CopyExternals("Shaders/shader.frag");
        Assert.Equal("new", fixture.BuildContent(Path.Combine("Shaders", "shader.frag")));

        var edited = fixture.BuildFile(Path.Combine("Shaders", "shader.frag"), "edited");
        File.SetLastWriteTimeUtc(edited, DateTime.UtcNow.AddHours(1));
        fixture.CopyExternals("Shaders/shader.frag");
        Assert.Equal("new", fixture.BuildContent(Path.Combine("Shaders", "shader.frag")));
    }

    [Fact]
    public void CopyExternals_HandlesReadOnlyModuleFilesOnRepeatedCopies()
    {
        using var fixture = new ExternalsFixture();
        var source = fixture.ModuleFile(Path.Combine("Mod", "Shaders", "shader.frag"), "module");
        File.SetAttributes(source, FileAttributes.ReadOnly);

        fixture.CopyExternals("Shaders/shader.frag");
        fixture.CopyExternals("Shaders/shader.frag");

        Assert.Equal("module", fixture.BuildContent(Path.Combine("Shaders", "shader.frag")));
    }

    [Fact]
    public void CopyExternals_FindsFilesInTheModuleRootAsWell()
    {
        using var fixture = new ExternalsFixture();
        fixture.ModuleFile(Path.Combine("Shaders", "root.frag"), "from-root");

        fixture.CopyExternals("Shaders/root.frag");

        Assert.Equal("from-root", fixture.BuildContent(Path.Combine("Shaders", "root.frag")));
    }

    [Fact]
    public void CopyExternals_DoesNotOverwriteExistingProjectFiles()
    {
        using var fixture = new ExternalsFixture();
        fixture.ModuleFile(Path.Combine("Mod", "Shaders", "shader.frag"), "module");
        var existing = Path.Combine(fixture.ProjectPath, "Shaders", "shader.frag");
        Directory.CreateDirectory(Path.GetDirectoryName(existing));
        File.WriteAllText(existing, "project");

        fixture.CopyExternals("Shaders/shader.frag");

        Assert.Equal("project", File.ReadAllText(existing));
        Assert.Equal("module", fixture.BuildContent(Path.Combine("Shaders", "shader.frag")));
    }

    [Fact]
    public void CopyExternals_ReportsMissingFiles()
    {
        using var fixture = new ExternalsFixture();
        var exception = Assert.Throws<TargetInvocationException>(() => fixture.CopyExternals("Shaders/missing.frag"));
        Assert.IsType<FileNotFoundException>(exception.InnerException);
    }

    private sealed class ExternalsFixture : IDisposable
    {
        private readonly string Directory;
        public string ProjectPath { get; }
        private readonly string ModulePath;
        private readonly Module Module;
        private readonly Project Project;

        public ExternalsFixture()
        {
            Directory = Path.Combine(Path.GetTempPath(), $"TypeD-externals-{Guid.NewGuid():N}");
            ProjectPath = Path.Combine(Directory, "Game");
            ModulePath = Path.Combine(Directory, "ModFolder");
            System.IO.Directory.CreateDirectory(ProjectPath);
            System.IO.Directory.CreateDirectory(ModulePath);

            Project = CreateProject(ProjectPath);

            var typeO = (ModuleTypeO)Activator.CreateInstance(typeof(ModuleTypeO), nonPublic: true);
            typeO.DevModuleName = "DevMod";
            Module = new Module { Name = "Mod", Version = $"{ModulePath};local" };
            typeof(Module).GetProperty(nameof(Module.TypeO)).SetValue(Module, typeO);
        }

        public void CopyExternals(params string[] externals)
        {
            Module.TypeO.Externals = externals.ToList();
            var modelType = typeof(IModuleModel).Assembly.GetType("TypeD.Models.ModuleModel");
            var method = modelType.GetMethod("CopyExternals", BindingFlags.Static | BindingFlags.NonPublic);
            method.Invoke(null, new object[] { Project, Module, true });
        }

        public string ModuleFile(string relativePath, string content)
        {
            var path = Path.Combine(ModulePath, relativePath);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }

        public string BuildFile(string relativePath, string content)
        {
            var path = Path.Combine(Project.ProjectBuildOutputPath, relativePath);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }

        public string BuildContent(string relativePath)
        {
            return File.ReadAllText(Path.Combine(Project.ProjectBuildOutputPath, relativePath));
        }

        public string EditorContent(string relativePath)
        {
            return File.ReadAllText(Path.Combine(Project.ProjectModuleEditorContentPath, relativePath));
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

        public void Dispose()
        {
            foreach (var file in System.IO.Directory.GetFiles(Directory, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }
}
