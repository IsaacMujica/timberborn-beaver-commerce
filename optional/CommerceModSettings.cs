using BeaverExpeditions;
using Bindito.Core;
using ModSettings.Core;
using Timberborn.Modding;
using Timberborn.SettingsSystem;

namespace BeaverCommerce.Settings
{
    public sealed class SettingsConfigurator : Configurator
    {
        protected override void Configure() => Bind<CommerceModSettings>().AsSingleton();
    }

    public sealed class CommerceModSettings : ModSettingsOwner
    {
        public CommerceModSettings(ISettings settings, ModSettingsOwnerRegistry registry, ModRepository repository)
            : base(settings, registry, repository)
        {
        }

        protected override string ModId => "LocalAI.BeaverCommerce";

        public override ModSettingsContext ChangeableOn => ModSettingsContext.All;

        public ModSetting<bool> OpenWithoutWonder { get; } =
            new ModSetting<bool>(false, ModSettingDescriptor.CreateLocalized("BeaverCommerce.Setting.OpenWithoutWonder"));

        public ModSetting<bool> LimitDocks { get; } =
            new ModSetting<bool>(true, ModSettingDescriptor.CreateLocalized("BeaverCommerce.Setting.LimitDocks"));

        public ModSetting<bool> Expeditions { get; } =
            new ModSetting<bool>(true, ModSettingDescriptor.CreateLocalized("BeaverExpeditions.Setting.Enabled"));

        public ModSetting<bool> ExpeditionsHalfPrice { get; } =
            new ModSetting<bool>(false, ModSettingDescriptor.CreateLocalized("BeaverExpeditions.Setting.HalfPrice"));

        public ModSetting<bool> NobodyDies { get; } =
            new ModSetting<bool>(false, ModSettingDescriptor.CreateLocalized("BeaverExpeditions.Setting.NobodyDies"));

        public ModSetting<bool> ManyTeams { get; } =
            new ModSetting<bool>(false, ModSettingDescriptor.CreateLocalized("BeaverExpeditions.Setting.ManyTeams"));

        public ModSetting<bool> Books { get; } =
            new ModSetting<bool>(true, ModSettingDescriptor.CreateLocalized("BeaverExpeditions.Setting.Books"));

        protected override void OnAfterLoad()
        {
            foreach (var setting in new[] { Expeditions, ExpeditionsHalfPrice, NobodyDies, ManyTeams, Books }) setting.ValueChanged += (_, _) => Apply();
            LimitDocks.ValueChanged += (_, _) => Apply();
            OpenWithoutWonder.ValueChanged += (_, _) => Apply();
            Apply();
        }

        private void Apply()
        {
            CommerceSettings.Set(OpenWithoutWonder.Value, LimitDocks.Value);
            ExpeditionSettings.Set(Expeditions.Value, ExpeditionsHalfPrice.Value ? 50 : 100, NobodyDies.Value, ManyTeams.Value, Books.Value);
        }
    }
}
