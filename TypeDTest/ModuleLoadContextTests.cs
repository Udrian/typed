using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using TypeD;

namespace TypeDTest;

public class ModuleLoadContextTests
{
    [Fact]
    public void Dependencies_ShareAssemblyAndBindingStateAcrossModuleContexts()
    {
        using var dependency = new DependencyFixture();
        var first = CreateContext("first", dependency.Path);
        var second = CreateContext("second", dependency.Path);

        var firstAssembly = first.LoadFromAssemblyName(dependency.Name);
        firstAssembly.GetType("BindingState").GetField("Initialized").SetValue(null, true);
        var secondAssembly = second.LoadFromAssemblyName(dependency.Name);

        Assert.Same(firstAssembly, secondAssembly);
        Assert.True((bool)secondAssembly.GetType("BindingState").GetField("Initialized").GetValue(null));
    }

    [Fact]
    public void Dependencies_ShareOneInstanceAcrossRequestedVersions()
    {
        using var dependency = new DependencyFixture();
        var first = CreateContext("first", dependency.Path);
        var second = CreateContext("second", dependency.Path);

        // Different assemblies are often compiled against different versions of the same dependency
        // (e.g. OpenTKAvalonia against OpenTK 4.8.2 and a module against OpenTK 4.9.4); both must
        // bind the same instance, since its static state (e.g. GL bindings) is initialized only once
        var firstAssembly = first.LoadFromAssemblyName(new AssemblyName($"{dependency.Name.Name}, Version=4.8.2.0"));
        var secondAssembly = second.LoadFromAssemblyName(new AssemblyName($"{dependency.Name.Name}, Version=4.9.4.0"));

        Assert.Same(firstAssembly, secondAssembly);
    }

    [Fact]
    public void GameAssembly_ResolvesDependenciesAlreadyLoadedByModules()
    {
        using var dependency = new DependencyFixture();
        var shared = CreateContext("module", dependency.Path).LoadFromAssemblyName(dependency.Name);
        shared.GetType("BindingState").GetField("Initialized").SetValue(null, true);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(
            typeof(TypeDInit).Assembly.GetType("TypeD.Models.ModuleModel", true).TypeHandle);

        var gameName = new AssemblyName("TestGame-" + Guid.NewGuid().ToString("N"));
        var game = new PersistedAssemblyBuilder(gameName, typeof(object).Assembly);
        var type = game.DefineDynamicModule(gameName.Name).DefineType("GameCode", TypeAttributes.Public);
        var method = type.DefineMethod("ReadBindingState", MethodAttributes.Public | MethodAttributes.Static, typeof(bool), Type.EmptyTypes);
        var il = method.GetILGenerator();
        il.Emit(OpCodes.Ldsfld, shared.GetType("BindingState").GetField("Initialized"));
        il.Emit(OpCodes.Ret);
        type.CreateType();
        using var bytes = new MemoryStream();
        game.Save(bytes);

        var loadedGame = Assembly.Load(bytes.ToArray());
        Assert.True((bool)loadedGame.GetType("GameCode").GetMethod("ReadBindingState").Invoke(null, null));
    }

    [Fact]
    public void ModuleAssemblies_StillLoadSeparateInstancesForReloads()
    {
        using var dependency = new DependencyFixture();
        var first = CreateContext("first-module", dependency.Path);
        var second = CreateContext("reloaded-module", dependency.Path);

        var firstAssembly = LoadFile(first, dependency.Path);
        var secondAssembly = LoadFile(second, dependency.Path);

        Assert.NotSame(firstAssembly, secondAssembly);
        Assert.Same(first, AssemblyLoadContext.GetLoadContext(firstAssembly));
        Assert.Same(second, AssemblyLoadContext.GetLoadContext(secondAssembly));
    }

    [Fact]
    public void RegisteredModule_TakesPriorityOverSharedDependency()
    {
        using var dependency = new DependencyFixture();
        var original = CreateContext("original", dependency.Path).LoadFromAssemblyName(dependency.Name);
        var latest = LoadFile(CreateContext("latest-module", dependency.Path), dependency.Path);
        var consumer = CreateContext("consumer", dependency.Path, name => name.Name == dependency.Name.Name ? latest : null);

        Assert.NotSame(original, latest);
        Assert.Same(latest, consumer.LoadFromAssemblyName(dependency.Name));
    }

    [Fact]
    public void NativeDependencies_LoadFromModuleRuntimeAssets()
    {
        using var dependency = new DependencyFixture();
        var rid = RuntimeInformation.RuntimeIdentifier;
        var nativeName = OperatingSystem.IsWindows() ? "libSkiaSharp.dll"
            : OperatingSystem.IsMacOS() ? "libSkiaSharp.dylib" : "libSkiaSharp.so";
        var nativeSource = System.IO.Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", nativeName);
        Assert.True(File.Exists(nativeSource), $"Missing test native library: {nativeSource}");
        var uniqueName = $"TypeDNativeFixture-{Guid.NewGuid():N}{System.IO.Path.GetExtension(nativeName)}";
        var nativeRelativePath = $"runtimes/{rid}/native/{uniqueName}";
        var nativeDirectory = System.IO.Path.Combine(dependency.Folder, "runtimes", rid, "native");
        Directory.CreateDirectory(nativeDirectory);
        File.Copy(nativeSource, System.IO.Path.Combine(nativeDirectory, uniqueName));
        var target = ".NETCoreApp,Version=v10.0";
        var manifest = new
        {
            runtimeTarget = new { name = target, signature = "" },
            targets = new Dictionary<string, object>
            {
                [target] = new Dictionary<string, object>
                {
                    ["NativeFixture/1.0.0"] = new
                    {
                        runtimeTargets = new Dictionary<string, object>
                        {
                            [nativeRelativePath] = new { rid, assetType = "native" }
                        }
                    }
                }
            },
            libraries = new Dictionary<string, object>
            {
                ["NativeFixture/1.0.0"] = new { type = "package", serviceable = false, sha512 = "" }
            }
        };
        File.WriteAllText(System.IO.Path.ChangeExtension(dependency.Path, ".deps.json"), JsonSerializer.Serialize(manifest));
        var context = CreateContext("native-module", dependency.Path);
        var assembly = LoadFile(context, dependency.Path);

        var handle = NativeLibrary.Load(uniqueName, assembly, null);
        try { Assert.NotEqual(IntPtr.Zero, handle); }
        finally { NativeLibrary.Free(handle); }
    }

    private static AssemblyLoadContext CreateContext(string name, string assemblyPath, Func<AssemblyName, Assembly> resolveModule = null)
    {
        var type = typeof(TypeDInit).Assembly.GetType("TypeD.Models.ModuleLoadContext", throwOnError: true);
        return (AssemblyLoadContext)Activator.CreateInstance(type,
            new object[] { name, assemblyPath, resolveModule ?? (Func<AssemblyName, Assembly>)(_ => null) });
    }

    private static Assembly LoadFile(AssemblyLoadContext context, string path) =>
        (Assembly)context.GetType().GetMethod("LoadFile").Invoke(context, new object[] { path });

    private sealed class DependencyFixture : IDisposable
    {
        public string Folder { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ModuleDependencyTests-" + Guid.NewGuid().ToString("N"));
        public AssemblyName Name { get; } = new("TestBindingDependency-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(Folder, Name.Name + ".dll");

        public DependencyFixture()
        {
            Directory.CreateDirectory(Folder);
            var assembly = new PersistedAssemblyBuilder(Name, typeof(object).Assembly);
            var type = assembly.DefineDynamicModule(Name.Name).DefineType("BindingState", TypeAttributes.Public);
            type.DefineField("Initialized", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
            type.CreateType();
            assembly.Save(Path);
        }

        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }
}