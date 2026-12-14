using System.Text.Json;
using TypeD.Helpers;
using TypeD.Models.Interfaces;

namespace TypeD.Models.Data.SaveContexts;

/// <summary>Persists editor-only JSON documents in a project's TypeO editor directory.</summary>
public sealed class EditorDataSaveContext : SaveContext
{
    private readonly Dictionary<string, JsonElement> _documents = new(StringComparer.Ordinal);

    /// <summary>Gets the revision of the pending documents.</summary>
    public long Revision { get; private set; }

    /// <inheritdoc/>
    public override void Init(IResourceModel resourceModel, object param = null) { }

    /// <summary>Queues a document under its file name.</summary>
    public void Set(string fileName, JsonElement value)
    {
        ValidateName(fileName);
        _documents[fileName] = value.Clone();
        Revision++;
    }

    /// <summary>Gets the pending contents of an editor document.</summary>
    public bool TryGet(string fileName, out JsonElement value) => _documents.TryGetValue(fileName, out value);

    /// <summary>Returns the project path for an editor document.</summary>
    public static string GetPath(Project project, string fileName)
    {
        ValidateName(fileName);
        return Path.Combine(project.ProjectTypeOPath, "editor", fileName);
    }

    /// <inheritdoc/>
    public override Task SaveAction(Project project) => Write(project);

    /// <inheritdoc/>
    public override Task SaveAutosaveAction(Project project, Project snapshotProject) => Write(snapshotProject);

    private Task Write(Project project)
    {
        var documents = _documents.ToArray();
        return Task.Run(() =>
        {
            foreach (var (name, value) in documents)
                JSON.Serialize(value, GetPath(project, name));
        });
    }

    private static void ValidateName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName
            || fileName == "." || fileName == "..")
            throw new ArgumentException("An editor document must have a simple file name.", nameof(fileName));
    }
}
