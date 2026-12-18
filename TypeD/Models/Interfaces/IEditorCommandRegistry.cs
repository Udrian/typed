using TypeD.Commands;
using TypeD.Models.Data;
using System.Text.Json;

namespace TypeD.Models.Interfaces
{
    /// <summary>Registry of editor commands that can be run from menus, the toolbar and keyboard shortcuts.</summary>
    public interface IEditorCommandRegistry : IModel
    {
        /// <summary>Gets all registered commands.</summary>
        IReadOnlyCollection<EditorCommand> Commands { get; }
        /// <summary>Registers a command that runs a delegate.</summary>
        /// <param name="id">The unique command id.</param>
        /// <param name="name">The display name.</param>
        /// <param name="description">The description of the command.</param>
        /// <param name="scope">The scope the command applies to.</param>
        /// <param name="defaultShortcut">The default shortcut, or <c>null</c> for none.</param>
        /// <param name="execute">The action to run.</param>
        /// <param name="canExecute">Optional condition that decides whether the command can run.</param>
        /// <param name="parameterProvider">Optional provider of the command parameter.</param>
        /// <returns>An object that unregisters the command when disposed.</returns>
        IDisposable Register(
            string id,
            string name,
            string description,
            string scope,
            string defaultShortcut,
            Action<object> execute,
            Predicate<object> canExecute = null,
            Func<object> parameterProvider = null);
        /// <summary>Registers a synchronous command that also accepts a validated JSON payload.</summary>
        /// <param name="id">The unique command id.</param>
        /// <param name="name">The display name.</param>
        /// <param name="description">The command description.</param>
        /// <param name="scope">The scope the command applies to.</param>
        /// <param name="defaultShortcut">The default shortcut, or null.</param>
        /// <param name="execute">The synchronous action to run. Do not pass an async void delegate.</param>
        /// <param name="jsonParameterParser">Validates the payload and produces the action's parameter, or throws on invalid input.</param>
        /// <param name="canExecute">Optional execution condition.</param>
        /// <param name="parameterProvider">Optional parameter provider for UI invocation.</param>
        /// <returns>A registration to dispose when the command's owner unloads.</returns>
        IDisposable RegisterJson(
            string id,
            string name,
            string description,
            string scope,
            string defaultShortcut,
            Action<object> execute,
            Func<JsonElement, object> jsonParameterParser,
            Predicate<object> canExecute = null,
            Func<object> parameterProvider = null);
        /// <summary>Registers a command that is implemented by a custom command.</summary>
        /// <param name="id">The unique command id.</param>
        /// <param name="name">The display name.</param>
        /// <param name="description">The description of the command.</param>
        /// <param name="scope">The scope the command applies to.</param>
        /// <param name="defaultShortcut">The default shortcut, or <c>null</c> for none.</param>
        /// <param name="customCommand">The custom command to run.</param>
        /// <param name="parameterProvider">Optional provider of the command parameter.</param>
        /// <returns>An object that unregisters the command when disposed.</returns>
        IDisposable Register(
            string id,
            string name,
            string description,
            string scope,
            string defaultShortcut,
            CustomCommand customCommand,
            Func<object> parameterProvider = null);
        /// <summary>Gets the custom command registered under an id.</summary>
        /// <typeparam name="T">The custom command type.</typeparam>
        /// <param name="id">The command id.</param>
        /// <returns>The custom command, or <c>null</c> if there is none.</returns>
        T GetCommand<T>(string id) where T : CustomCommand;
        /// <summary>Runs a command.</summary>
        /// <param name="id">The command id.</param>
        /// <param name="parameter">The command parameter, or <c>null</c> to use the registered parameter provider.</param>
        /// <returns><c>true</c> if the command was found and executed.</returns>
        bool Execute(string id, object parameter = null);
        /// <summary>Validates a JSON payload and runs an opted-in synchronous command, checking its execution condition.</summary>
        /// <param name="id">The command id.</param>
        /// <param name="payload">The command-specific JSON object.</param>
        /// <exception cref="ArgumentException">The command is unknown, unsupported, or the payload is invalid.</exception>
        /// <exception cref="InvalidOperationException">The command cannot currently execute.</exception>
        void ExecuteJson(string id, JsonElement payload);
        /// <summary>Runs the command bound to a shortcut.</summary>
        /// <param name="shortcut">The shortcut, e.g. "Ctrl+S".</param>
        /// <param name="scope">The scope the shortcut was pressed in.</param>
        /// <param name="parameter">The command parameter, or <c>null</c> to use the registered parameter provider.</param>
        /// <returns><c>true</c> if a command was found and executed.</returns>
        bool TryExecuteShortcut(string shortcut, string scope, object parameter = null);
    }
}
