using TypeD.Models;
using TypeD.Models.Data;
using TypeD.Models.Data.PropertyDefinitions;
using TypeD.Models.Data.SettingContexts;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers;
using TypeD.ViewModel;

namespace TypeD
{
    /// <summary>
    /// Registers the TypeD models and providers.
    /// </summary>
    public static class TypeDInit
    {
        /// <summary>Registers all TypeD models and providers with the resource model.</summary>
        /// <param name="resourceModel">The resource model to register with.</param>
        public static void Init(IResourceModel resourceModel)
        {
            ViewModelBase.ResourceModel = resourceModel;

            resourceModel.Add(new List<object>() {
            //Models
                new ModuleModel(),
                new TyperModel(),
                new ProjectModel(),
                new HookModel(),
                new SaveModel(),
                new CrashModel(),
                new UINotifyModel(),
                new LogModel(),
                new GameLogModel(),
                new RestoreModel(),
                new ComponentModel(),
                new SettingModel(),
                new PropertyModel(),
                new FormatVersionModel(),
                new IconModel(),
                new PanelModel(),
                new PropertyEditorModel(),
                new CommandHistoryModel(),
                new NodeSelectionModel(),
                new ViewerCameraModel(),
                new SimulationModel(),
                new NodeClipboardModel(),
                new EditorCommandRegistry(),
            // Providers
                new RecentProvider(),
                new ModuleProvider(),
                new ProjectProvider(),
                new ComponentProvider(),
                new ContentProvider(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TypeO", "Thumbnails"),
                    message => resourceModel.Get<ILogModel>().Log(message))
            });
            var properties = resourceModel.Get<IPropertyModel>();
            properties.Register(new BooleanPropertyDefinition());
            properties.Register(new StringPropertyDefinition());
            properties.Register(new StringListPropertyDefinition());
            properties.Register(new Int32PropertyDefinition());
            properties.Register(new DoublePropertyDefinition());
            properties.Register(new EnumPropertyDefinition());
            properties.RegisterTemplate(new DynamicComboBoxPropertyTemplate());
        }

        /// <summary>Starts watching a loaded project and initializes its settings.</summary>
        /// <param name="project">The loaded project.</param>
        /// <param name="resourceModel">The resource model.</param>
        public static void ProjectLoad(Project project, IResourceModel resourceModel)
        {
            ProjectLoad(project, resourceModel, startWatching: true);
        }

        /// <summary>Initializes a loaded project's settings and optionally starts watching its files.</summary>
        /// <param name="project">The loaded project.</param>
        /// <param name="resourceModel">The resource model.</param>
        /// <param name="startWatching">Whether to start watching immediately; project loading defers this until module preparation finishes.</param>
        public static void ProjectLoad(Project project, IResourceModel resourceModel, bool startWatching)
        {
            if (startWatching)
                resourceModel.Get<IProjectModel>().StartWatching(project);

            // Settings
            var SettingModel = resourceModel.Get<ISettingModel>();
            SettingModel.InitContext<MainWindowSettingContext>(project);
            SettingModel.InitContext<AutosaveSettingContext>(project);
            BrandingSettingContext.LoadWorkspace(project.Location);
            SettingModel.InitContext<BrandingSettingContext>(project);
            SettingModel.InitContext<ThemeSettingContext>(project);
            SettingModel.InitContext<ModuleSettingContext>(project);
        }

        /// <summary>Stops watching an unloaded project and removes its settings.</summary>
        /// <param name="project">The unloaded project.</param>
        /// <param name="resourceModel">The resource model.</param>
        public static void ProjectUnload(Project project, IResourceModel resourceModel)
        {
            resourceModel.Get<IProjectModel>().StopWatching(project);

            // Settings
            var SettingModel = resourceModel.Get<ISettingModel>();
            SettingModel.RemoveContext<MainWindowSettingContext>();
            SettingModel.RemoveContext<AutosaveSettingContext>();
            SettingModel.RemoveContext<BrandingSettingContext>();
            SettingModel.RemoveContext<ModuleSettingContext>();
            SettingModel.InitContext<ThemeSettingContext>(null);
            SettingModel.InitContext<AutosaveSettingContext>(null);
        }
    }
}
