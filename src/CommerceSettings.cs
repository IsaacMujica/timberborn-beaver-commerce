namespace BeaverCommerce
{
    /// <summary>Set by the settings page, which only exists when eMka's Mod Settings is installed.</summary>
    public static class CommerceSettings
    {
        public static bool OpenWithoutWonder { get; private set; }

        public static bool LimitDocks { get; private set; } = true;

        public static void Set(bool openWithoutWonder, bool limitDocks)
        {
            OpenWithoutWonder = openWithoutWonder;
            LimitDocks = limitDocks;
        }
    }
}
