using System;
using System.IO;
using System.Reflection;
using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.ModManagerScene;
using Timberborn.TemplateInstantiation;
using Timberborn.ToolSystem;
using Timberborn.Workshops;
using UnityEngine;

namespace BeaverCommerce
{
    public sealed class CommerceStarter : IModStarter
    {
        internal static string ModPath { get; private set; }

        public void StartMod(IModEnvironment modEnvironment) => ModPath = modEnvironment.ModPath;
    }

    [Context("Game")]
    public sealed class CommerceConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<Ledger>().AsSingleton();
            Bind<IRiverNews>().To<RiverNews>().AsSingleton();
            Bind<DockFragment>().AsSingleton();
            Bind<TownsWindow>().AsSingleton();
            Bind<GiftLocker>().AsSingleton();
            Bind<GiftGiver>().AsSingleton();
            Bind<TradeDock>().AsTransient();
            Bind<VehicleMover>().AsTransient();
            MultiBind<IToolLocker>().ToExisting<GiftLocker>();
            MultiBind<IBlueprintModifierProvider>().To<PartnerLinks>().AsSingleton();
            MultiBind<TemplateModule>().ToProvider<Templates>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<Panels>().AsSingleton();
            OptionalModSettings.Install(Install);
        }

        private sealed class Templates : IProvider<TemplateModule>
        {
            public TemplateModule Get()
            {
                var builder = new TemplateModule.Builder();
                builder.AddDecorator<CommerceTradeDockSpec, VehicleMover>();
                builder.AddDecorator<CommerceTradeDockSpec, TradeDock>();
                // The game's own mark for a workshop whose recipe isn't chosen from the stock list. It hides that list; DockFragment has its own.
                builder.AddDecorator<CommerceTradeDockSpec, AutomaticRecipeManufactory>();
                return builder.Build();
            }
        }

        private sealed class Panels : IProvider<EntityPanelModule>
        {
            private readonly DockFragment _fragment;

            public Panels(DockFragment fragment) => _fragment = fragment;

            public EntityPanelModule Get()
            {
                var builder = new EntityPanelModule.Builder();
                builder.AddMiddleFragment(_fragment);
                return builder.Build();
            }
        }
    }

    [Context("MainMenu")]
    public sealed class CommerceMenuConfigurator : Configurator
    {
        protected override void Configure() => OptionalModSettings.Install(Install);
    }

    /// <summary>Adds the settings page when eMka's Mod Settings is installed. Its part of the mod is kept in a .bin file,
    /// because the game would load a .dll at once and fail without Mod Settings.</summary>
    internal static class OptionalModSettings
    {
        private const string FileName = "BeaverCommerce.ModSettings.bin";
        private const string ConfiguratorName = "BeaverCommerce.Settings.SettingsConfigurator";
        private static Assembly _assembly;

        internal static void Install(Action<IConfigurator> install)
        {
            try
            {
                if (Find("ModSettings.Core") == null) return;
                if (_assembly == null)
                {
                    AppDomain.CurrentDomain.AssemblyResolve += (_, args) => Find(new AssemblyName(args.Name).Name);
                    _assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(CommerceStarter.ModPath, FileName)));
                }

                install((IConfigurator)Activator.CreateInstance(_assembly.GetType(ConfiguratorName, true)));
            }
            catch (Exception error)
            {
                Debug.LogError(Ledger.Mark + "the settings page could not be added: " + error);
            }
        }

        private static Assembly Find(string name)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == name) return assembly;
            }

            return null;
        }
    }
}
