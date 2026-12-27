using TypeD.Code;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Interfaces;

namespace TypeD.Models.Data.SaveContexts
{
    /// <summary>
    /// Save context that generates and saves code files.
    /// </summary>
    public class CodeSaveContext : SaveContext
    {
        private readonly object SyncRoot = new();
        private readonly Dictionary<string, long> Revisions = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private long NextRevision;
        private IHookModel HookModel;

        // Properties
        /// <summary>Gets or sets the code generators whose output is saved. Use Queue and Remove to modify the queue.</summary>
        public List<Codalyzer> Codes { get; set; }

        // Constructors
        /// <inheritdoc/>
        public override void Init(IResourceModel resourceModel, object param = null)
        {
            Codes = new List<Codalyzer>();
            HookModel = resourceModel.Get<IHookModel>();
        }

        // Functions
        /// <summary>Queues the latest revision of a code generator.</summary>
        public void Queue(Codalyzer code)
        {
            var path = SourcePath(code);
            lock (SyncRoot)
            {
                Codes.RemoveAll(existing => SamePath(SourcePath(existing), path));
                Codes.Add(code);
                Revisions[path] = ++NextRevision;
            }
        }

        /// <summary>Gets whether the specified code is still waiting to be saved.</summary>
        public bool IsPending(Codalyzer code)
        {
            var path = SourcePath(code);
            lock (SyncRoot)
                return Codes.Any(existing => SamePath(SourcePath(existing), path));
        }

        /// <summary>Removes code from the queue.</summary>
        public void Remove(Codalyzer code)
        {
            var path = SourcePath(code);
            bool removed;
            lock (SyncRoot)
            {
                removed = Codes.RemoveAll(existing => SamePath(SourcePath(existing), path)) > 0;
                Revisions.Remove(path);
            }
            if (removed)
                HookModel.Shoot(new CodeSaveStateChangedHook { Code = code });
        }

        /// <inheritdoc/>
        public override async Task SaveAction(Project project)
        {
            List<(Codalyzer Code, string Path, long Revision)> pending;
            lock (SyncRoot)
            {
                pending = Codes.Select(code =>
                {
                    var path = SourcePath(code);
                    return (code, path, Revisions.GetValueOrDefault(path));
                }).ToList();
            }

            foreach (var entry in pending)
            {
                var saved = await Task.Run(() =>
                {
                    if (!IsCurrent(entry.Path, entry.Revision))
                        return false;
                    entry.Code.Generate();
                    if (!IsCurrent(entry.Path, entry.Revision))
                        return false;
                    entry.Code.Save();
                    return true;
                });
                if (!saved)
                    continue;
                lock (SyncRoot)
                {
                    if (IsCurrent(entry.Path, entry.Revision))
                    {
                        Codes.RemoveAll(code => SamePath(SourcePath(code), entry.Path));
                        Revisions.Remove(entry.Path);
                    }
                }
                HookModel.Shoot(new CodeSaveStateChangedHook { Code = entry.Code });
            }
        }

        /// <inheritdoc/>
        public override Task SaveAutosaveAction(Project project, Project snapshotProject)
        {
            List<Codalyzer> pending;
            lock (SyncRoot)
                pending = Codes.ToList();
            return Task.Run(() =>
            {
                foreach (var code in pending)
                    code.SaveForAutosave(snapshotProject);
            });
        }

        private static string SourcePath(Codalyzer code) => code.FilePath(code.SourceProject ?? code.Project);

        private bool IsCurrent(string path, long revision)
        {
            lock (SyncRoot)
                return Revisions.GetValueOrDefault(path) == revision
                    && Codes.Any(code => SamePath(SourcePath(code), path));
        }

        private static bool SamePath(string first, string second) =>
            string.Equals(first, second, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
