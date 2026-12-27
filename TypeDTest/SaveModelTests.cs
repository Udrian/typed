using TypeD;
using TypeD.Code;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Data.SaveContexts;
using TypeD.Models.Interfaces;
using System.Reflection;
using System.Text.Json;

namespace TypeDTest;

public class SaveModelTests
{
    [Fact]
    public async Task Save_ProcessesContextsAddedBySaveCallbacks()
    {
        var resources = InitializeResources();
        var model = resources.Get<ISaveModel>();
        var calls = new List<string>();
        model.GetSaveContext<FirstContext>().Save = () =>
        {
            calls.Add("first");
            model.GetSaveContext<SecondContext>().Save = () => calls.Add("second");
            model.AddSave<SecondContext>();
        };
        model.AddSave<FirstContext>();

        await model.Save(null);

        Assert.Equal(new[] { "first", "second" }, calls);
        Assert.False(model.AnythingToSave);
    }

    [Fact]
    public async Task Save_AllowsCallbacksToReadUnmodifiedContexts()
    {
        var model = InitializeResources().Get<ISaveModel>();
        model.GetSaveContext<FirstContext>().Save = () => model.GetSaveContext<SecondContext>();
        model.AddSave<FirstContext>();

        await model.Save(null);

        Assert.False(model.AnythingToSave);
    }

    [Fact]
    public async Task Save_PreservesPendingChangesWhenCallbackFails()
    {
        var model = InitializeResources().Get<ISaveModel>();
        var context = model.GetSaveContext<FirstContext>();
        context.Save = () => throw new InvalidOperationException("Save failed");
        model.AddSave<FirstContext>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => model.Save(null));

        Assert.True(model.AnythingToSave);
        context.Save = () => { };
        await model.Save(null);
        Assert.False(model.AnythingToSave);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CodeQueuedDuringSaveRemainsPendingUntilTheNewRevisionIsSaved(bool blockDuringWrite)
    {
        var resources = InitializeResources();
        var saves = resources.Get<ISaveModel>();
        var projects = resources.Get<IProjectModel>();
        projects.Init(resources);
        var project = CreateProject(Path.GetTempPath());
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var code = new TestCode("First");
        var generated = 0;
        var written = 0;
        void WaitForRelease(int revision)
        {
            if (revision == 1)
            {
                firstStarted.TrySetResult();
                releaseFirst.Task.GetAwaiter().GetResult();
            }
            else
            {
                secondStarted.TrySetResult();
                releaseSecond.Task.GetAwaiter().GetResult();
            }
        }
        code.OnGenerate = () =>
        {
            var revision = Interlocked.Increment(ref generated);
            if (!blockDuringWrite)
                WaitForRelease(revision);
        };
        code.OnSave = () =>
        {
            var revision = Interlocked.Increment(ref written);
            if (blockDuringWrite)
                WaitForRelease(revision);
        };
        projects.InitCode(project, code);
        projects.SaveCode(code);
        var context = saves.GetSaveContext<CodeSaveContext>();
        var saving = saves.Save(null);
        try
        {
            await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            projects.SaveCode(code);
            releaseFirst.TrySetResult();
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(context.IsPending(code));
            releaseSecond.TrySetResult();
            await saving.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(context.IsPending(code));
            Assert.Equal(2, generated);
        }
        finally
        {
            releaseFirst.TrySetResult();
            releaseSecond.TrySetResult();
        }
    }

    [Fact]
    public async Task CodeSaveFailureKeepsOnlyUnfinishedCodePending()
    {
        var resources = InitializeResources();
        var saves = resources.Get<ISaveModel>();
        var projects = resources.Get<IProjectModel>();
        projects.Init(resources);
        var project = CreateProject(Path.GetTempPath());
        var first = new TestCode("First");
        var second = new TestCode("Second");
        var completed = new List<Codalyzer>();
        resources.Get<IHookModel>().AddHook<CodeSaveStateChangedHook>(hook => completed.Add(hook.Code));
        projects.InitCode(project, first);
        projects.InitCode(project, second);
        first.OnGenerate = () => { };
        second.OnGenerate = () => throw new IOException("Generation failed");
        projects.SaveCode(first);
        projects.SaveCode(second);
        var context = saves.GetSaveContext<CodeSaveContext>();

        await Assert.ThrowsAsync<IOException>(() => saves.Save(null));

        Assert.False(context.IsPending(first));
        Assert.True(context.IsPending(second));
        Assert.Equal(new[] { first }, completed);
        second.OnGenerate = () => { };
        await saves.Save(null);
        Assert.Equal(new[] { first, second }, completed);
        Assert.False(context.IsPending(second));
    }

    [Fact]
    public async Task RemovedCodeIsNotGeneratedFromAnOlderSaveSnapshot()
    {
        var resources = InitializeResources();
        var saves = resources.Get<ISaveModel>();
        var projects = resources.Get<IProjectModel>();
        projects.Init(resources);
        var project = CreateProject(Path.GetTempPath());
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TestCode("First");
        var second = new TestCode("Second");
        var secondGenerated = false;
        first.OnGenerate = () =>
        {
            started.TrySetResult();
            release.Task.GetAwaiter().GetResult();
        };
        second.OnGenerate = () => secondGenerated = true;
        projects.InitCode(project, first);
        projects.InitCode(project, second);
        projects.SaveCode(first);
        projects.SaveCode(second);
        var context = saves.GetSaveContext<CodeSaveContext>();
        var saving = saves.Save(null);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            context.Remove(second);
            release.TrySetResult();
            await saving.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(secondGenerated);
            Assert.False(context.IsPending(second));
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [Fact]
    public async Task AutosaveDoesNotClearOrRedirectQueuedCode()
    {
        var resources = InitializeResources();
        var saves = resources.Get<ISaveModel>();
        var projects = resources.Get<IProjectModel>();
        projects.Init(resources);
        var project = CreateProject(Path.GetTempPath());
        var snapshot = CreateProject(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var code = new TestCode("First");
        projects.InitCode(project, code);
        code.OnAutosave = snapshotProject =>
        {
            typeof(Codalyzer).GetProperty(nameof(Codalyzer.Project)).SetValue(code, snapshotProject);
            try
            {
                started.TrySetResult();
                release.Task.GetAwaiter().GetResult();
            }
            finally
            {
                typeof(Codalyzer).GetProperty(nameof(Codalyzer.Project)).SetValue(code, project);
            }
        };
        projects.SaveCode(code);
        var context = saves.GetSaveContext<CodeSaveContext>();
        var autosaving = context.SaveAutosaveAction(project, snapshot);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            projects.SaveCode(code);
            Assert.True(context.IsPending(code));
            Assert.Single(context.Codes);
            release.TrySetResult();
            await autosaving.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(context.IsPending(code));
            Assert.Single(context.Codes);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [Fact]
    public async Task CreateAutosave_WritesPendingChangesToCopyAndKeepsThemPending()
    {
        var resources = InitializeResources();
        var model = resources.Get<ISaveModel>();
        var temporaryRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var projectPath = Path.Combine(temporaryRoot, "project");
        var snapshotPath = Path.Combine(temporaryRoot, "autosave");
        Directory.CreateDirectory(projectPath);
        File.WriteAllText(Path.Combine(projectPath, "saved.txt"), "latest save");
        var constructor = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var projectData = JsonSerializer.Deserialize(
            """{"ProjectName":"Game","CSSolutionPath":"Game.sln","CSProjName":"Game"}""",
            constructor.GetParameters()[1].ParameterType);
        var project = (Project)constructor.Invoke(new[] { projectPath, projectData });
        model.GetSaveContext<AutosaveTestContext>().PendingValue = "unsaved edit";
        model.AddSave<AutosaveTestContext>();

        try
        {
            await model.CreateAutosave(project, snapshotPath);

            Assert.Equal("latest save", File.ReadAllText(Path.Combine(projectPath, "saved.txt")));
            Assert.Equal("latest save", File.ReadAllText(Path.Combine(snapshotPath, "saved.txt")));
            Assert.Equal("unsaved edit", File.ReadAllText(Path.Combine(snapshotPath, "pending.txt")));
            Assert.True(model.AnythingToSave);
        }
        finally
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    private static IResourceModel InitializeResources()
    {
        var resources = new TestResourceModel();
        TypeDInit.Init(resources);
        resources.Get<IUINotifyModel>().Init(resources);
        resources.Get<ISaveModel>().Init(resources);
        return resources;
    }

    private static Project CreateProject(string directory)
    {
        var constructor = typeof(Project).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var data = JsonSerializer.Deserialize(
            """{"ProjectName":"Game","CSSolutionPath":"Game.sln","CSProjName":"Game"}""",
            constructor.GetParameters()[1].ParameterType);
        return (Project)constructor.Invoke(new[] { directory, data });
    }

    private sealed class TestCode : Codalyzer
    {
        public Action OnGenerate { get; set; }
        public Action OnSave { get; set; }
        public Action<Project> OnAutosave { get; set; }

        public TestCode(string name)
        {
            Namespace = "Game";
            ClassName = name;
        }

        protected override void InitClass() { }
        public override void Generate() => OnGenerate?.Invoke();
        public override void Save() => OnSave?.Invoke();
        public override void SaveForAutosave(Project snapshotProject) => OnAutosave(snapshotProject);
    }

    public class FirstContext : SaveContext
    {
        public Action Save { get; set; }

        public override void Init(IResourceModel resourceModel, object param = null) { }

        public override Task SaveAction(Project project)
        {
            Save();
            return Task.CompletedTask;
        }
    }

    public class SecondContext : FirstContext { }

    public class AutosaveTestContext : SaveContext
    {
        public string PendingValue { get; set; }

        public override void Init(IResourceModel resourceModel, object param = null) { }

        public override Task SaveAction(Project project) => Task.CompletedTask;

        public override Task SaveAutosaveAction(Project project, Project snapshotProject)
        {
            File.WriteAllText(Path.Combine(snapshotProject.Location, "pending.txt"), PendingValue);
            return Task.CompletedTask;
        }
    }
}
